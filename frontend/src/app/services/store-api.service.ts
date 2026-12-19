import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AuthResponse,
  CartDto,
  OrderDto,
  PagedResult,
  ProductDto,
  ProductType,
  RoleDto
} from '../models/store.models';
import { environment } from '../../environments/environment';

@Injectable({ providedIn: 'root' })
export class StoreApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;

  // Auth
  signup(email: string, fullName: string, password: string): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.baseUrl}/auth/signup`, { email, fullName, password });
  }

  login(email: string, password: string): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.baseUrl}/auth/login`, { email, password });
  }

  // Catalogue
  searchProducts(filters: {
    search?: string;
    type?: ProductType | '';
    franchise?: string;
    pageSize?: number;
    continuationToken?: string | null;
  }): Observable<PagedResult<ProductDto>> {
    let params = new HttpParams().set('pageSize', filters.pageSize ?? 10);
    if (filters.search?.trim()) params = params.set('search', filters.search.trim());
    if (filters.type) params = params.set('type', filters.type);
    if (filters.franchise?.trim()) params = params.set('franchise', filters.franchise.trim());
    if (filters.continuationToken) params = params.set('continuationToken', filters.continuationToken);

    return this.http.get<PagedResult<ProductDto>>(`${this.baseUrl}/products`, { params });
  }

  getProduct(franchise: string, id: string): Observable<ProductDto> {
    return this.http.get<ProductDto>(
      `${this.baseUrl}/products/${encodeURIComponent(franchise)}/${encodeURIComponent(id)}`
    );
  }

  updatePrice(franchise: string, id: string, newPriceInr: number, reason: string, eTag: string): Observable<ProductDto> {
    return this.http.patch<ProductDto>(
      `${this.baseUrl}/products/${encodeURIComponent(franchise)}/${encodeURIComponent(id)}/price`,
      { newPriceInr, reason, eTag }
    );
  }

  adjustStock(franchise: string, id: string, delta: number, reason: string, eTag: string): Observable<ProductDto> {
    return this.http.patch<ProductDto>(
      `${this.baseUrl}/products/${encodeURIComponent(franchise)}/${encodeURIComponent(id)}/stock`,
      { delta, reason, eTag }
    );
  }

  // Cart (Idempotent with client-generated X-Request-Id)
  getCart(): Observable<CartDto> {
    return this.http.get<CartDto>(`${this.baseUrl}/cart`);
  }

  upsertCartItem(requestId: string, productId: string, franchise: string, quantity: number): Observable<CartDto> {
    const headers = new HttpHeaders().set('X-Request-Id', requestId);
    return this.http.put<CartDto>(
      `${this.baseUrl}/cart/items`,
      { productId, franchise, quantity },
      { headers }
    );
  }

  removeCartItem(requestId: string, productId: string): Observable<CartDto> {
    const headers = new HttpHeaders().set('X-Request-Id', requestId);
    return this.http.delete<CartDto>(`${this.baseUrl}/cart/items/${encodeURIComponent(productId)}`, { headers });
  }

  acknowledgeCartChanges(): Observable<CartDto> {
    return this.http.post<CartDto>(`${this.baseUrl}/cart/acknowledge`, {});
  }

  // Checkout & Orders (Idempotent with client-generated OrderId)
  checkout(orderId: string): Observable<OrderDto> {
    return this.http.post<OrderDto>(`${this.baseUrl}/orders/checkout`, { orderId });
  }

  getOrders(filters: {
    fromUtc?: string;
    toUtc?: string;
    pageSize?: number;
    continuationToken?: string | null;
  }): Observable<PagedResult<OrderDto>> {
    let params = new HttpParams().set('pageSize', filters.pageSize ?? 10);
    if (filters.fromUtc) params = params.set('fromUtc', filters.fromUtc);
    if (filters.toUtc) params = params.set('toUtc', filters.toUtc);
    if (filters.continuationToken) params = params.set('continuationToken', filters.continuationToken);

    return this.http.get<PagedResult<OrderDto>>(`${this.baseUrl}/orders`, { params });
  }

  // Roles & Permissions (Admin)
  getAvailablePermissions(): Observable<string[]> {
    return this.http.get<string[]>(`${this.baseUrl}/roles/permissions`);
  }

  getRoles(): Observable<RoleDto[]> {
    return this.http.get<RoleDto[]>(`${this.baseUrl}/roles`);
  }

  createRole(name: string, permissions: string[]): Observable<RoleDto> {
    return this.http.post<RoleDto>(`${this.baseUrl}/roles`, { name, permissions });
  }

  updateRolePermissions(roleId: string, permissions: string[]): Observable<RoleDto> {
    return this.http.put<RoleDto>(`${this.baseUrl}/roles/${encodeURIComponent(roleId)}/permissions`, { permissions });
  }

  assignUserRoles(email: string, roleIds: string[]): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/roles/assign`, { email, roleIds });
  }

  createProduct(payload: {
    name: string;
    type: ProductType;
    franchise: string;
    description: string;
    priceInr: number;
    initialStockQuantity: number;
    editionLabel?: string;
  }): Observable<ProductDto> {
    return this.http.post<ProductDto>(`${this.baseUrl}/products`, payload);
  }

}
