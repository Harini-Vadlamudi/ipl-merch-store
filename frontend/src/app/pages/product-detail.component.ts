import { Component, OnInit, inject, signal } from '@angular/core';
import { CurrencyPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { StoreApiService } from '../services/store-api.service';
import { AuthService } from '../services/auth.service';
import { ApiProblemDetails, ProductDto } from '../models/store.models';

@Component({
  selector: 'app-product-detail',
  standalone: true,
  imports: [CurrencyPipe, FormsModule, RouterLink],
  template: `
    <p><a routerLink="/products">&larr; Back to Catalogue</a></p>

    @if (message()) {
      <div role="status" aria-live="polite" class="success-banner">{{ message() }}</div>
    }
    @if (error()) {
      <div role="alert" aria-live="assertive" class="error-banner">
        {{ error() }}
        @if (pendingCartRequestId) {
          <button type="button" (click)="addToCart(true)">Retry Add (Same Request ID)</button>
        }
      </div>
    }

    @if (product(); as p) {
      <article class="card">
        <span class="tag">{{ p.franchise }} • {{ p.type }}</span>
        <h1>{{ p.name }}</h1>
        <p>{{ p.description }}</p>
        @if (p.editionLabel) {
          <p><strong>Edition:</strong> {{ p.editionLabel }}</p>
        }
        <p class="price">{{ p.priceInr | currency:'INR':'symbol':'1.2-2' }}</p>
        <p><strong>Stock Available:</strong> {{ p.stockQuantity }}</p>

        @if (auth.hasPermission('cart:manage')) {
          <div class="inline-form">
            <label for="qty">Quantity (1–10):</label>
            <input id="qty" type="number" min="1" [max]="maxSelectable(p)" [(ngModel)]="quantity" />
            <button type="button" [disabled]="!p.inStock || submitting()" (click)="addToCart(false)">
              {{ submitting() ? 'Adding...' : 'Add to Cart' }}
            </button>
          </div>
        }
      </article>

      @if (auth.hasPermission('catalogue:write')) {
        <section class="card admin-panel" aria-label="Admin Price and Stock Controls">
          <h2>Admin Controls (Optimistic Concurrency ETag)</h2>

          <form (ngSubmit)="savePrice(p)" class="inline-form">
            <label for="newPrice">New Price (₹):</label>
            <input id="newPrice" name="newPrice" type="number" step="0.01" [(ngModel)]="newPrice" required />
            <label for="priceReason">Reason:</label>
            <input id="priceReason" name="priceReason" [(ngModel)]="priceReason" placeholder="e.g., Matchday pricing" required />
            <button type="submit">Update Price</button>
          </form>

          <form (ngSubmit)="saveStock(p)" class="inline-form">
            <label for="stockDelta">Stock Delta (+/-):</label>
            <input id="stockDelta" name="stockDelta" type="number" [(ngModel)]="stockDelta" required />
            <label for="stockReason">Reason:</label>
            <input id="stockReason" name="stockReason" [(ngModel)]="stockReason" placeholder="e.g., Restock shipment" required />
            <button type="submit">Adjust Stock</button>
          </form>
        </section>
      }
    }
  `
})
export class ProductDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly api = inject(StoreApiService);
  readonly auth = inject(AuthService);

  product = signal<ProductDto | null>(null);
  message = signal<string | null>(null);
  error = signal<string | null>(null);
  submitting = signal(false);

  quantity = 1;
  pendingCartRequestId: string | null = null;

  newPrice = 0;
  priceReason = 'Manual admin adjustment';
  stockDelta = 0;
  stockReason = 'Inventory restock';

  ngOnInit(): void {
    const franchise = this.route.snapshot.paramMap.get('franchise')!;
    const id = this.route.snapshot.paramMap.get('id')!;
    this.loadProduct(franchise, id);
  }

  loadProduct(franchise: string, id: string): void {
    this.api.getProduct(franchise, id).subscribe({
      next: (p) => {
        this.product.set(p);
        this.newPrice = p.priceInr;
      },
      error: (err) => this.error.set((err.error as ApiProblemDetails)?.detail || 'Product not found.')
    });
  }

  maxSelectable(p: ProductDto): number {
    return Math.min(10, Math.max(1, p.stockQuantity));
  }

  addToCart(isRetry: boolean): void {
    const p = this.product();
    if (!p) return;

    if (!isRetry || !this.pendingCartRequestId) {
      this.pendingCartRequestId = crypto.randomUUID();
    }

    this.submitting.set(true);
    this.error.set(null);
    this.message.set(null);

    this.api.upsertCartItem(this.pendingCartRequestId, p.id, p.franchise, this.quantity).subscribe({
      next: () => {
        this.message.set(`Cart updated: ${this.quantity} × ${p.name}.`);
        this.pendingCartRequestId = null;
        this.submitting.set(false);
      },
      error: (err) => {
        const problem = err.error as ApiProblemDetails | undefined;
        this.error.set(problem?.detail || 'Failed to update cart.');
        this.submitting.set(false);
      }
    });
  }

  savePrice(p: ProductDto): void {
    this.error.set(null);
    this.message.set(null);
    this.api.updatePrice(p.franchise, p.id, this.newPrice, this.priceReason, p.eTag).subscribe({
      next: (updated) => {
        this.product.set(updated);
        this.message.set(`Price updated to ₹${updated.priceInr.toFixed(2)}.`);
      },
      error: (err) => {
        const problem = err.error as ApiProblemDetails | undefined;
        this.error.set(problem?.detail || 'Price update failed.');
        if (err.status === 412) this.loadProduct(p.franchise, p.id);
      }
    });
  }

  saveStock(p: ProductDto): void {
    this.error.set(null);
    this.message.set(null);
    this.api.adjustStock(p.franchise, p.id, this.stockDelta, this.stockReason, p.eTag).subscribe({
      next: (updated) => {
        this.product.set(updated);
        this.message.set(`Stock updated to ${updated.stockQuantity}.`);
      },
      error: (err) => {
        const problem = err.error as ApiProblemDetails | undefined;
        this.error.set(problem?.detail || 'Stock update failed.');
        if (err.status === 412) this.loadProduct(p.franchise, p.id);
      }
    });
  }
}
