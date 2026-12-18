// src/app/app.routes.ts
import { inject } from '@angular/core';
import { CanActivateFn, Router, Routes } from '@angular/router';
import { AuthService } from './services/auth.service';
import { LoginComponent } from './pages/login.component';
import { SignupComponent } from './pages/signup.component';
import { AdminRolesComponent } from './pages/admin-roles.component';
import { CatalogueComponent } from './pages/catalogue.component';
import { ProductDetailComponent } from './pages/product-detail.component';
import { CartComponent } from './pages/cart.component';
import { OrderHistoryComponent } from './pages/order-history.component';

const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return auth.isLoggedIn() ? true : router.createUrlTree(['/login']);
};

export const routes: Routes = [
  { path: '', redirectTo: 'login', pathMatch: 'full' },
  { path: 'login', component: LoginComponent },
  { path: 'signup', component: SignupComponent },
  { path: 'products', component: CatalogueComponent, canActivate: [authGuard] },
  { path: 'products/:franchise/:id', component: ProductDetailComponent, canActivate: [authGuard] },
  { path: 'cart', component: CartComponent, canActivate: [authGuard] },
  { path: 'orders', component: OrderHistoryComponent, canActivate: [authGuard] },
  { path: 'admin/roles', component: AdminRolesComponent, canActivate: [authGuard] },
  { path: '**', redirectTo: 'login' }
];
