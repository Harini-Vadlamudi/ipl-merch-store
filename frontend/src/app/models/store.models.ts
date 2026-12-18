export type ProductType = 'Jersey' | 'Cap' | 'Flag' | 'SignedPhotograph' | 'Other';

export interface AuthResponse {
  accessToken: string;
  userId: string;
  email: string;
  fullName: string;
  roles: string[];
  permissions: string[];
}

export interface RoleDto {
  id: string;
  name: string;
  permissions: string[];
}

export interface ProductDto {
  id: string;
  name: string;
  type: ProductType;
  franchise: string;
  description: string;
  priceInr: number;
  stockQuantity: number;
  inStock: boolean;
  eTag: string;
  editionLabel?: string | null;
}

export interface PagedResult<T> {
  items: T[];
  continuationToken: string | null;
  hasMore: boolean;
  totalCount?: number | null;
}

export interface CartLine {
  productId: string;
  productName: string;
  franchise: string;
  quantity: number;
  unitPriceInr: number;
  previousUnitPriceInr?: number | null;
  lastKnownStock: number;
  hasPriceChanged: boolean;
  hasStockWarning: boolean;
  warningMessage?: string | null;
}

export interface CartDto {
  userId: string;
  lines: CartLine[];
  totalInr: number;
  requiresPriceOrStockAcknowledgement: boolean;
}

export interface OrderLine {
  productId: string;
  productName: string;
  franchise: string;
  quantity: number;
  unitPriceInr: number;
  lineTotalInr: number;
}

export interface OrderDto {
  orderId: string;
  userId: string;
  createdAtUtc: string;
  lines: OrderLine[];
  totalInr: number;
}

export interface ApiProblemDetails {
  status?: number;
  title?: string;
  detail?: string;
  correlationId?: string;
  updatedCart?: CartDto;
  failingLines?: string[];
}
