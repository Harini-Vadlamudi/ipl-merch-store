import { Component, OnInit, inject, signal } from '@angular/core';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { StoreApiService } from '../services/store-api.service';
import { ApiProblemDetails, OrderDto } from '../models/store.models';

@Component({
  selector: 'app-order-history',
  standalone: true,
  imports: [CurrencyPipe, DatePipe, FormsModule],
  template: `
    <section aria-labelledby="orders-heading">
      <h1 id="orders-heading">Your Order History (Times shown in IST)</h1>

      <form class="filter-bar" (ngSubmit)="loadOrders(null)">
        <div class="field">
          <label for="fromDate">From Date (IST)</label>
          <input id="fromDate" name="fromDate" type="date" [(ngModel)]="fromDate" />
        </div>

        <div class="field">
          <label for="toDate">To Date (IST)</label>
          <input id="toDate" name="toDate" type="date" [(ngModel)]="toDate" />
        </div>

        <button type="submit">Filter Orders</button>
        <button type="button" (click)="clearDates()">Clear</button>
      </form>

      @if (error()) {
        <div role="alert" aria-live="assertive" class="error-banner">{{ error() }}</div>
      }

      @if (loading()) {
        <p aria-busy="true">Loading orders...</p>
      } @else {
        @for (order of orders(); track order.orderId) {
          <article class="card order-card">
            <header class="order-header">
              <span><strong>Order ID:</strong> <code>{{ order.orderId }}</code></span>
              <span><strong>Placed:</strong> {{ order.createdAtUtc | date:'medium':'Asia/Kolkata' }} IST</span>
              <span><strong>Total:</strong> {{ order.totalInr | currency:'INR':'symbol':'1.2-2' }}</span>
            </header>

            <table class="data-table">
              <thead>
                <tr>
                  <th>Item</th>
                  <th>Franchise</th>
                  <th>Unit Price at Purchase</th>
                  <th>Qty</th>
                  <th>Line Total</th>
                </tr>
              </thead>
              <tbody>
                @for (line of order.lines; track line.productId) {
                  <tr>
                    <td>{{ line.productName }}</td>
                    <td>{{ line.franchise }}</td>
                    <td>{{ line.unitPriceInr | currency:'INR':'symbol':'1.2-2' }}</td>
                    <td>{{ line.quantity }}</td>
                    <td>{{ line.lineTotalInr | currency:'INR':'symbol':'1.2-2' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </article>
        } @empty {
          <p>No orders found for the selected range.</p>
        }

        @if (nextToken()) {
          <button type="button" (click)="loadOrders(nextToken())">Load Older Orders &rarr;</button>
        }
      }
    </section>
  `
})
export class OrderHistoryComponent implements OnInit {
  private readonly api = inject(StoreApiService);

  fromDate = '';
  toDate = '';

  orders = signal<OrderDto[]>([]);
  loading = signal(false);
  error = signal<string | null>(null);
  nextToken = signal<string | null>(null);

  ngOnInit(): void {
    this.loadOrders(null);
  }

  clearDates(): void {
    this.fromDate = '';
    this.toDate = '';
    this.loadOrders(null);
  }

  loadOrders(token: string | null): void {
    this.loading.set(true);
    this.error.set(null);

    const fromUtc = this.fromDate ? new Date(`${this.fromDate}T00:00:00+05:30`).toISOString() : undefined;
    const toUtc = this.toDate ? new Date(`${this.toDate}T23:59:59+05:30`).toISOString() : undefined;

    this.api.getOrders({ fromUtc, toUtc, pageSize: 10, continuationToken: token }).subscribe({
      next: (res) => {
        this.orders.set(token ? [...this.orders(), ...res.items] : res.items);
        this.nextToken.set(res.continuationToken);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set((err.error as ApiProblemDetails)?.detail || 'Failed to load orders.');
        this.loading.set(false);
      }
    });
  }
}
