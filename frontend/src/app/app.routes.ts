import { Routes } from '@angular/router';
import { authGuard, adminGuard } from './core/guards';

export const routes: Routes = [
  { path: '', loadComponent: () => import('./pages/shop.component').then(m => m.ShopComponent) },
  { path: 'cart', loadComponent: () => import('./pages/cart.component').then(m => m.CartComponent) },
  { path: 'login', loadComponent: () => import('./pages/auth.component').then(m => m.AuthComponent) },
  { path: 'register', loadComponent: () => import('./pages/auth.component').then(m => m.AuthComponent), data: { mode: 'register' } },
  { path: 'orders', canActivate: [authGuard], loadComponent: () => import('./pages/orders.component').then(m => m.OrdersComponent) },
  { path: 'ledger', canActivate: [authGuard], loadComponent: () => import('./pages/ledger.component').then(m => m.LedgerComponent) },
  { path: 'payment/esewa/success', loadComponent: () => import('./pages/esewa-callback.component').then(m => m.EsewaCallbackComponent), data: { result: 'success' } },
  { path: 'payment/esewa/failure', loadComponent: () => import('./pages/esewa-callback.component').then(m => m.EsewaCallbackComponent), data: { result: 'failure' } },
  { path: 'admin', canActivate: [adminGuard], loadComponent: () => import('./pages/admin/admin.component').then(m => m.AdminComponent) },
  { path: '**', redirectTo: '' }
];
