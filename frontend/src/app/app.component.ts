import { Component, OnInit, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { CommonModule } from '@angular/common';
import { AuthService } from './core/auth.service';
import { CartService } from './core/cart.service';
import { ApiService } from './core/api.service';
import { environment } from '../environments/environment';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <nav class="navbar navbar-expand-lg bg-white border-bottom sticky-top shadow-sm">
      <div class="container">
        <a class="navbar-brand d-flex align-items-center gap-2 fw-bold" style="color: var(--rm-primary)" routerLink="/">
          <img *ngIf="logoUrl" [src]="logoUrl" alt="Logo" class="navbar-brand-logo">
          <i *ngIf="!logoUrl" class="bi bi-basket2-fill fs-4"></i>
          <span>{{ businessName }}</span>
        </a>
        <button class="navbar-toggler" type="button" data-bs-toggle="collapse" data-bs-target="#mainNav">
          <span class="navbar-toggler-icon"></span>
        </button>
        <div class="collapse navbar-collapse" id="mainNav">
          <ul class="navbar-nav me-auto mb-2 mb-lg-0">
            <li class="nav-item"><a class="nav-link" routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{exact:true}">Shop Rice</a></li>
            <li class="nav-item" *ngIf="auth.user()"><a class="nav-link" routerLink="/orders" routerLinkActive="active">My Orders</a></li>
            <li class="nav-item" *ngIf="auth.user()"><a class="nav-link" routerLink="/ledger" routerLinkActive="active">Khata (Ledger)</a></li>
            <li class="nav-item" *ngIf="auth.isAdmin()"><a class="nav-link text-success fw-semibold" routerLink="/admin" routerLinkActive="active">Admin Portal</a></li>
          </ul>
          <div class="d-flex align-items-center gap-2">
            <a class="btn btn-outline-success position-relative btn-sm" routerLink="/cart">
              <i class="bi bi-cart3"></i> Cart
              <span *ngIf="cart.count() > 0" class="badge rounded-pill bg-success ms-1">{{ cart.count() }}</span>
            </a>
            <ng-container *ngIf="auth.user() as u; else guest">
              <span class="text-muted small d-none d-md-inline">{{ u.fullName }}</span>
              <button class="btn btn-outline-secondary btn-sm" (click)="logout()">Logout</button>
            </ng-container>
            <ng-template #guest>
              <a class="btn btn-outline-secondary btn-sm" routerLink="/login">Sign In</a>
              <a class="btn btn-mill btn-sm" routerLink="/register">Register</a>
            </ng-template>
          </div>
        </div>
      </div>
    </nav>

    <main class="container py-4">
      <router-outlet></router-outlet>
    </main>

    <footer class="bg-white border-top py-4 mt-5">
      <div class="container d-flex flex-wrap justify-content-between align-items-center text-muted small">
        <span>&copy; {{ year }} {{ businessName }} — Retail 1 kg packs to Wholesale Quintals</span>
        <span>eSewa &middot; Cash on Delivery &middot; Khata Credit</span>
      </div>
    </footer>
  `
})
export class AppComponent implements OnInit {
  auth = inject(AuthService);
  cart = inject(CartService);
  api = inject(ApiService);
  router = inject(Router);
  businessName = 'Annapurna Rice Mill';
  logoUrl = '';
  year = new Date().getFullYear();

  ngOnInit() {
    this.api.getSettings().subscribe({
      next: s => {
        if (s['BusinessName']) this.businessName = s['BusinessName'];
        if (s['LogoUrl']) this.logoUrl = environment.apiUrl + s['LogoUrl'];
      },
      error: () => {}
    });
  }

  logout() {
    this.auth.logout();
    this.router.navigate(['/']);
  }
}
