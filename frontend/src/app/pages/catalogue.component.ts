import { Component, OnInit, inject, signal } from '@angular/core';
import { CurrencyPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { StoreApiService } from '../services/store-api.service';
import { AuthService } from '../services/auth.service';
import { ApiProblemDetails, ProductDto, ProductType } from '../models/store.models';

@Component({
  selector: 'app-catalogue',
  standalone: true,
  imports: [CurrencyPipe, FormsModule, RouterLink],
  template: `
    <section aria-labelledby="catalogue-heading">
      <h1 id="catalogue-heading">Official IPL Franchise Merchandise</h1>
        @if (auth.hasPermission('catalogue:write')) {
        <details class="card">
          <summary><strong>+ Admin: Add New Merchandise Product</strong></summary>
          <form (ngSubmit)="createProduct()" class="filter-bar" style="margin-top: 1rem;">
            <div class="field">
              <label for="newName">Name</label>
              <input id="newName" name="newName" [(ngModel)]="newProd.name" required />
            </div>
            <div class="field">
              <label for="newType">Type</label>
              <select id="newType" name="newType" [(ngModel)]="newProd.type">
                <option value="Jersey">Jersey</option>
                <option value="Cap">Cap</option>
                <option value="Flag">Flag</option>
                <option value="SignedPhotograph">Signed Photograph</option>
                <option value="Other">Other</option>
              </select>
            </div>
            <div class="field">
              <label for="newFranchise">Franchise</label>
              <select id="newFranchise" name="newFranchise" [(ngModel)]="newProd.franchise" required>
                @for (f of franchises; track f) {
                  <option [value]="f">{{ f }}</option>
                }
              </select>
            </div>
            <div class="field">
              <label for="newDesc">Description</label>
              <input id="newDesc" name="newDesc" [(ngModel)]="newProd.description" required />
            </div>
            <div class="field">
              <label for="newPrice">Price (₹)</label>
              <input id="newPrice" name="newPrice" type="number" step="0.01" min="0" [(ngModel)]="newProd.priceInr" required />
            </div>
            <div class="field">
              <label for="newStock">Initial Stock</label>
              <input id="newStock" name="newStock" type="number" min="0" [(ngModel)]="newProd.initialStockQuantity" required />
            </div>
            <button type="submit">Add Product</button>
          </form>
        </details>
      }

      <form class="filter-bar" (ngSubmit)="applyFilters()" aria-label="Filter Products">
        <div class="field">
          <label for="search">Search by Name</label>
          <input id="search" name="search" [(ngModel)]="search" placeholder="e.g., Jersey, Cap..." />
        </div>

        <div class="field">
          <label for="typeFilter">Type</label>
          <select id="typeFilter" name="type" [(ngModel)]="type">
            <option value="">All Types</option>
            <option value="Jersey">Jersey</option>
            <option value="Cap">Cap</option>
            <option value="Flag">Flag</option>
            <option value="SignedPhotograph">Signed Photograph</option>
            <option value="Other">Other</option>
          </select>
        </div>

        <div class="field">
          <label for="franchiseFilter">Franchise</label>
           <select id="franchiseFilter" name="franchise" [(ngModel)]="franchise">
            <option value="">All Franchises</option>
            @for (f of franchises; track f) {
              <option [value]="f">{{ f }}</option>
            }
          </select>
        </div>

        <div class="field">
          <label for="pageSize">Page Size</label>
          <select id="pageSize" name="pageSize" [(ngModel)]="pageSize">
            <option [ngValue]="2">2 (Walkthrough Demo)</option>
            <option [ngValue]="10">10</option>
            <option [ngValue]="20">20</option>
          </select>
        </div>

        <button type="submit">Search</button>
        <button type="button" (click)="resetFilters()">Reset</button>
      </form>

      @if (toast()) {
        <div role="status" aria-live="polite" class="success-banner">{{ toast() }}</div>
      }
      @if (error()) {
        <div role="alert" aria-live="assertive" class="error-banner">
          {{ error() }}
          <button type="button" (click)="loadPage(currentToken())">Retry</button>
        </div>
      }

      @if (loading()) {
        <p aria-busy="true">Loading merchandise...</p>
      } @else {
        <div class="product-grid">
          @for (p of products(); track p.id) {
            <article class="card product-card">
              <span class="tag">{{ p.franchise }} • {{ p.type }}</span>
              <h2>
                <a [routerLink]="['/products', p.franchise, p.id]">{{ p.name }}</a>
              </h2>
              @if (p.editionLabel) {
                <p class="edition">{{ p.editionLabel }}</p>
              }
              <p class="price">{{ p.priceInr | currency:'INR':'symbol':'1.2-2' }}</p>
              <p [class.out-of-stock]="!p.inStock">
                {{ p.inStock ? 'In Stock (' + p.stockQuantity + ' left)' : 'Out of Stock' }}
              </p>

              @if (auth.hasPermission('cart:manage')) {
                <button
                  type="button"
                  [disabled]="!p.inStock || addingProductId() === p.id"
                  (click)="quickAdd(p)">
                  {{ addingProductId() === p.id ? 'Adding...' : 'Add 1 to Cart' }}
                </button>
              }
            </article>
          } @empty {
            <p>No merchandise matched your filters.</p>
          }
        </div>

        <div class="pagination-bar">
          @if (tokenHistory().length > 0) {
            <button type="button" (click)="firstPage()">Back to First Page</button>
          }
          @if (nextToken()) {
            <button type="button" (click)="nextPage()">Next Page &rarr;</button>
          }
        </div>
      }
    </section>
  `
})
export class CatalogueComponent implements OnInit {
  private readonly api = inject(StoreApiService);
  readonly auth = inject(AuthService);

  search = '';
  type: ProductType | '' = '';
  franchise = '';
  pageSize = 10;

  products = signal<ProductDto[]>([]);
  loading = signal(false);
  error = signal<string | null>(null);
  toast = signal<string | null>(null);
  addingProductId = signal<string | null>(null);

  currentToken = signal<string | null>(null);
  nextToken = signal<string | null>(null);
  tokenHistory = signal<string[]>([]);

  ngOnInit(): void {
    this.loadPage(null);
  }

  applyFilters(): void {
    this.tokenHistory.set([]);
    this.loadPage(null);
  }

  resetFilters(): void {
    this.search = '';
    this.type = '';
    this.franchise = '';
    this.pageSize = 10;
    this.applyFilters();
  }

  firstPage(): void {
    this.tokenHistory.set([]);
    this.loadPage(null);
  }

  nextPage(): void {
    const next = this.nextToken();
    if (!next) return;
    this.tokenHistory.update((h) => [...h, this.currentToken() ?? '']);
    this.loadPage(next);
  }

  loadPage(token: string | null): void {
    this.loading.set(true);
    this.error.set(null);
    this.currentToken.set(token);

    this.api
      .searchProducts({
        search: this.search,
        type: this.type,
        franchise: this.franchise,
        pageSize: this.pageSize,
        continuationToken: token
      })
      .subscribe({
        next: (res) => {
          this.products.set(res.items);
          this.nextToken.set(res.continuationToken);
          this.loading.set(false);
        },
        error: (err) => {
          const problem = err.error as ApiProblemDetails | undefined;
          this.error.set(problem?.detail || 'Failed to load products.');
          this.loading.set(false);
        }
      });
  }

  quickAdd(product: ProductDto): void {
    const requestId = crypto.randomUUID(); // Client-generated idempotency key
    this.addingProductId.set(product.id);
    this.toast.set(null);
    this.error.set(null);

    this.api.upsertCartItem(requestId, product.id, product.franchise, 1).subscribe({
      next: () => {
        this.toast.set(`Added 1 × ${product.name} to your cart.`);
        this.addingProductId.set(null);
      },
      error: (err) => {
        const problem = err.error as ApiProblemDetails | undefined;
        this.error.set(problem?.detail || 'Could not add item to cart.');
        this.addingProductId.set(null);
      }
    });
  }

  newProd = {
    name: '',
    type: 'Jersey' as ProductType,
    franchise: '',
    description: '',
    priceInr: 999,
    initialStockQuantity: 25
  };

  createProduct(): void {
    this.error.set(null);
    this.toast.set(null);
    this.api.createProduct(this.newProd).subscribe({
      next: (created) => {
        this.toast.set(`Created '${created.name}' under ${created.franchise}.`);
        this.newProd = { name: '', type: 'Jersey', franchise: '', description: '', priceInr: 999, initialStockQuantity: 25 };
        this.firstPage();
      },
      error: (err) => {
        const body = err.error;
        const validationMsgs = body?.errors ? Object.values(body.errors).flat().join(' ') : null;
        this.error.set(body?.detail || validationMsgs || 'Failed to create product.');
      }
    });
  }

  readonly franchises = [
    'Chennai Super Kings',
    'Mumbai Indians',
    'Royal Challengers Bengaluru',
    'Kolkata Knight Riders',
    'Sunrisers Hyderabad',
    'Rajasthan Royals',
    'Delhi Capitals',
    'Punjab Kings',
    'Gujarat Titans',
    'Lucknow Super Giants'
  ];
}
