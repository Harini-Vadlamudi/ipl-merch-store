import { Component, OnInit, inject, signal } from '@angular/core';
import { CurrencyPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { StoreApiService } from '../services/store-api.service';
import { ApiProblemDetails, CartDto, CartLine } from '../models/store.models';

@Component({
  selector: 'app-cart',
  standalone: true,
  imports: [CurrencyPipe, FormsModule, RouterLink],
  template: `
    <section aria-labelledby="cart-heading">
      <h1 id="cart-heading">Your Shopping Cart</h1>

      @if (error()) {
        <div role="alert" aria-live="assertive" class="error-banner">
          <p>{{ error() }}</p>
          @if (failingLines().length > 0) {
            <ul>
              @for (line of failingLines(); track line) {
                <li>{{ line }}</li>
              }
            </ul>
          }
          @if (pendingOrderId) {
            <button type="button" (click)="placeOrder(true)">Retry Checkout (Same Order ID)</button>
          }
        </div>
      }

      @if (loading()) {
        <p aria-busy="true">Loading cart...</p>
      } @else if (cart(); as c) {
        @if (c.requiresPriceOrStockAcknowledgement) {
          <div role="alert" aria-live="assertive" class="warning-banner">
            <strong>Attention:</strong> Prices or stock levels changed since you added items to your cart.
            Review the updated line items below and accept the new total before checking out.
            <button type="button" (click)="acceptChanges()">Accept Updated Total</button>
          </div>
        }

        @if (c.lines.length === 0) {
          <p>Your cart is empty. <a routerLink="/products">Browse IPL Merchandise</a>.</p>
        } @else {
          <table class="data-table">
            <thead>
              <tr>
                <th>Product</th>
                <th>Franchise</th>
                <th>Unit Price</th>
                <th>Quantity (1–10)</th>
                <th>Line Total</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (line of c.lines; track line.productId) {
                <tr>
                  <td>
                    {{ line.productName }}
                    @if (line.hasPriceChanged) {
                      <span class="badge-warn">
                        Price changed from {{ line.previousUnitPriceInr | currency:'INR':'symbol':'1.2-2' }}
                      </span>
                    }
                    @if (line.hasStockWarning) {
                      <span class="badge-err">{{ line.warningMessage }}</span>
                    }
                  </td>
                  <td>{{ line.franchise }}</td>
                  <td>{{ line.unitPriceInr | currency:'INR':'symbol':'1.2-2' }}</td>
                  <td>
                    <label class="sr-only" [for]="'qty-' + line.productId">Quantity for {{ line.productName }}</label>
                    <input
                      [id]="'qty-' + line.productId"
                      type="number"
                      min="1"
                      [max]="line.lastKnownStock < 10 ? line.lastKnownStock : 10"
                      [ngModel]="line.quantity"
                      (ngModelChange)="updateQuantity(line, $event)" />
                  </td>
                  <td>{{ (line.unitPriceInr * line.quantity) | currency:'INR':'symbol':'1.2-2' }}</td>
                  <td>
                    <button type="button" (click)="removeItem(line)">Remove</button>
                  </td>
                </tr>
              }
            </tbody>
          </table>

          <div class="checkout-box">
            <p class="total"><strong>Cart Total (incl. taxes):</strong> {{ c.totalInr | currency:'INR':'symbol':'1.2-2' }}</p>
            <button
              type="button"
              [disabled]="c.requiresPriceOrStockAcknowledgement || checkingOut()"
              (click)="placeOrder(false)">
              {{ checkingOut() ? 'Processing Order...' : 'Place Order' }}
            </button>
          </div>
        }
      }
    </section>
  `
})
export class CartComponent implements OnInit {
  private readonly api = inject(StoreApiService);
  private readonly router = inject(Router);

  cart = signal<CartDto | null>(null);
  loading = signal(false);
  checkingOut = signal(false);
  error = signal<string | null>(null);
  failingLines = signal<string[]>([]);

  // Preserved across retries so retried checkouts never create duplicate orders
  pendingOrderId: string | null = null;

  ngOnInit(): void {
    this.loadCart();
  }

  loadCart(): void {
    this.loading.set(true);
    this.api.getCart().subscribe({
      next: (c) => {
        this.cart.set(c);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set((err.error as ApiProblemDetails)?.detail || 'Failed to load cart.');
        this.loading.set(false);
      }
    });
  }

  updateQuantity(line: CartLine, newQty: number): void {
    if (!newQty || newQty < 1 || newQty > 10) {
        this.error.set('Quantity must be between 1 and 10.');
        return;
    }
    if (newQty > line.lastKnownStock) {
        this.error.set(`Only ${line.lastKnownStock} units available for ${line.productName}.`);
        // Force input UI back to valid quantity
        this.cart.update((c) => (c ? { ...c, lines: [...c.lines] } : null));
        return;
    }
    this.error.set(null);
    const requestId = crypto.randomUUID();

    this.api.upsertCartItem(requestId, line.productId, line.franchise, newQty).subscribe({
        next: (updated) => {
        this.cart.set(updated);
        this.pendingOrderId = null;
        },
        error: (err) => {
        this.error.set((err.error as ApiProblemDetails)?.detail || 'Could not update quantity.');
        this.loadCart(); // Re-sync UI input with actual server cart state
        }
    });
  }

  removeItem(line: CartLine): void {
    this.error.set(null);
    const requestId = crypto.randomUUID();

    this.api.removeCartItem(requestId, line.productId).subscribe({
      next: (updated) => {
        this.cart.set(updated);
        this.pendingOrderId = null;
      },
      error: (err) => this.error.set((err.error as ApiProblemDetails)?.detail || 'Could not remove item.')
    });
  }

  acceptChanges(): void {
    this.error.set(null);
    this.api.acknowledgeCartChanges().subscribe({
      next: (updated) => this.cart.set(updated),
      error: (err) => this.error.set((err.error as ApiProblemDetails)?.detail || 'Failed to acknowledge changes.')
    });
  }

  placeOrder(isRetry: boolean): void {
    if (this.checkingOut()) return;

    if (!isRetry || !this.pendingOrderId) {
      this.pendingOrderId = crypto.randomUUID();
    }

    this.checkingOut.set(true);
    this.error.set(null);
    this.failingLines.set([]);

    this.api.checkout(this.pendingOrderId).subscribe({
      next: () => {
        this.pendingOrderId = null;
        this.checkingOut.set(false);
        this.router.navigateByUrl('/orders');
      },
      error: (err) => {
        const problem = err.error as ApiProblemDetails | undefined;
        this.error.set(problem?.detail || 'Checkout failed.');
        if (problem?.failingLines) this.failingLines.set(problem.failingLines);
        if (problem?.updatedCart) this.cart.set(problem.updatedCart);
        this.checkingOut.set(false);
      }
    });
  }
}
