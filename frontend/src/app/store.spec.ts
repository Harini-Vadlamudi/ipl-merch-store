// frontend/src/app/store.spec.ts
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { StoreApiService } from './services/store-api.service';
import { CartComponent } from './pages/cart.component';

describe('IPL Store Frontend Contract & Component Tests', () => {
  let api: StoreApiService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [CartComponent],
      providers: [
        provideRouter([{ path: 'orders', children: [] }]),
        provideHttpClient(),
        provideHttpClientTesting()
        ]
    });
    api = TestBed.inject(StoreApiService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('sends client-generated X-Request-Id header on cart mutations', () => {
    api.upsertCartItem('req-uuid-999', 'prod-mi', 'Mumbai Indians', 2).subscribe();

    const req = httpMock.expectOne('http://localhost:5000/api/v1/cart/items');
    expect(req.request.method).toBe('PUT');
    expect(req.request.headers.get('X-Request-Id')).toBe('req-uuid-999');
    expect(req.request.body).toEqual({
      productId: 'prod-mi',
      franchise: 'Mumbai Indians',
      quantity: 2
    });
    req.flush({ userId: 'asha', lines: [], totalInr: 3998, requiresPriceOrStockAcknowledgement: false });
  });

  it('displays price-changed warning banner and blocks checkout until accepted', () => {
    const fixture = TestBed.createComponent(CartComponent);
    fixture.detectChanges();

    const cartReq = httpMock.expectOne('http://localhost:5000/api/v1/cart');
    cartReq.flush({
      userId: 'asha',
      totalInr: 1647,
      requiresPriceOrStockAcknowledgement: true,
      lines: [
        {
          productId: 'prod-csk',
          productName: 'CSK Cap',
          franchise: 'Chennai Super Kings',
          quantity: 3,
          unitPriceInr: 549,
          previousUnitPriceInr: 499,
          lastKnownStock: 100,
          hasPriceChanged: true,
          hasStockWarning: false
        }
      ]
    });

    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;

    expect(compiled.querySelector('.warning-banner')?.textContent).toContain('Prices or stock levels changed');
    const checkoutBtn = compiled.querySelector('.checkout-box button') as HTMLButtonElement;
    expect(checkoutBtn.disabled).toBe(true);
  });

  it('reuses the exact same OrderId across checkout retries (double-submit/retry safety)', () => {
    const fixture = TestBed.createComponent(CartComponent);
    const component = fixture.componentInstance;
    fixture.detectChanges();

    httpMock.expectOne('http://localhost:5000/api/v1/cart').flush({
      userId: 'asha',
      totalInr: 1999,
      requiresPriceOrStockAcknowledgement: false,
      lines: [
        {
          productId: 'prod-mi',
          productName: 'MI Jersey',
          franchise: 'Mumbai Indians',
          quantity: 1,
          unitPriceInr: 1999,
          lastKnownStock: 50,
          hasPriceChanged: false,
          hasStockWarning: false
        }
      ]
    });

    // First attempt fails with transient network/conflict error
    component.placeOrder(false);
    const firstReq = httpMock.expectOne('http://localhost:5000/api/v1/orders/checkout');
    const generatedOrderId = firstReq.request.body.orderId;
    expect(generatedOrderId).toBeTruthy();
    firstReq.flush({ detail: 'Temporary timeout' }, { status: 503, statusText: 'Service Unavailable' });

    // Retry reuses the exact same client-generated OrderId
    component.placeOrder(true);
    const retryReq = httpMock.expectOne('http://localhost:5000/api/v1/orders/checkout');
    expect(retryReq.request.body.orderId).toBe(generatedOrderId);
    retryReq.flush({ orderId: generatedOrderId, userId: 'asha', createdAtUtc: new Date().toISOString(), lines: [], totalInr: 1999 });
  });
});
