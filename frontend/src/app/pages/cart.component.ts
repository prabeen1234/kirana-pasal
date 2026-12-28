import { Component, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { CartService } from '../core/cart.service';
import { AuthService } from '../core/auth.service';
import { ApiService, submitEsewaForm } from '../core/api.service';

@Component({
  selector: 'app-cart',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <h2 class="fw-bold mb-3">Your Cart</h2>
    <div *ngIf="!cart.items().length" class="card p-5 text-center">
      <p class="text-muted mb-3">Your cart is empty. Order a single 5 kg bag or bulk sacks.</p>
      <a routerLink="/" class="btn btn-mill mx-auto">Browse Rice</a>
    </div>

    <div class="row g-4" *ngIf="cart.items().length">
      <div class="col-lg-7">
        <div class="card p-3">
          <div *ngFor="let i of cart.items()" class="d-flex justify-content-between align-items-center py-2 border-bottom">
            <div>
              <div class="fw-semibold">{{ i.product.name }} — {{ i.pack.label }}</div>
              <div class="small text-muted">Rs. {{ i.pack.price | number:'1.0-0' }} each &middot; {{ i.pack.weightKg * i.quantity }} kg</div>
            </div>
            <div class="d-flex align-items-center gap-2">
              <button class="btn btn-sm btn-outline-secondary" (click)="cart.updateQty(i.pack.id, i.quantity - 1)">-</button>
              <span class="fw-semibold px-1">{{ i.quantity }}</span>
              <button class="btn btn-sm btn-outline-secondary" (click)="cart.updateQty(i.pack.id, i.quantity + 1)">+</button>
              <button class="btn btn-sm btn-outline-danger ms-2" (click)="cart.remove(i.pack.id)"><i class="bi bi-trash"></i></button>
            </div>
          </div>
          <div class="pt-3 d-flex justify-content-between fw-bold">
            <span>Total Weight: {{ cart.totalKg() | number:'1.0-2' }} kg</span>
            <span>Subtotal: Rs. {{ cart.subtotal() | number:'1.0-0' }}</span>
          </div>
        </div>
      </div>

      <div class="col-lg-5">
        <div class="card p-3">
          <h5 class="fw-bold mb-3">Checkout</h5>
          <div *ngIf="error" class="alert alert-danger py-2 small">{{ error }}</div>
          <div class="mb-2">
            <label class="form-label small">Contact Name</label>
            <input class="form-control form-control-sm" [(ngModel)]="contactName">
          </div>
          <div class="mb-2">
            <label class="form-label small">Phone Number</label>
            <input class="form-control form-control-sm" [(ngModel)]="contactPhone">
          </div>
          <div class="mb-2">
            <label class="form-label small">Delivery Mode</label>
            <select class="form-select form-select-sm" [(ngModel)]="deliveryMode">
              <option [ngValue]="1">Local / Bulk Delivery</option>
              <option [ngValue]="0">Mill Pickup</option>
            </select>
          </div>
          <div class="mb-2" *ngIf="deliveryMode !== 0">
            <label class="form-label small">Delivery Address</label>
            <input class="form-control form-control-sm" [(ngModel)]="deliveryAddress" placeholder="Street / Chowk / City">
          </div>
          <div class="mb-3">
            <label class="form-label small">Payment Mode</label>
            <select class="form-select form-select-sm" [(ngModel)]="paymentMode">
              <option [ngValue]="0">eSewa (Online ePay v2)</option>
              <option [ngValue]="1">Cash on Delivery (COD)</option>
              <option [ngValue]="2">Credit / Pay Later (Udharo)</option>
            </select>
          </div>
          <div class="mb-3" *ngIf="paymentMode === 2">
            <label class="form-label small">Optional Advance (Rs.)</label>
            <input type="number" class="form-control form-control-sm" [(ngModel)]="advanceAmount" min="0">
          </div>
          <button class="btn btn-mill w-100" [disabled]="submitting" (click)="placeOrder()">
            {{ submitting ? 'Processing...' : 'Place Order' }}
          </button>
        </div>
      </div>
    </div>
  `
})
export class CartComponent {
  cart = inject(CartService);
  auth = inject(AuthService);
  api = inject(ApiService);
  router = inject(Router);

  contactName = this.auth.user()?.fullName || '';
  contactPhone = this.auth.user()?.phone || '';
  deliveryAddress = this.auth.user()?.address || '';
  deliveryMode = 1;
  paymentMode = 1;
  advanceAmount = 0;
  submitting = false;
  error = '';

  placeOrder() {
    if (!this.auth.user()) { this.router.navigate(['/login']); return; }
    this.error = '';
    this.submitting = true;
    const payload = {
      items: this.cart.items().map(i => ({ packSizeId: i.pack.id, quantity: i.quantity })),
      paymentMode: this.paymentMode,
      deliveryMode: this.deliveryMode,
      contactName: this.contactName,
      contactPhone: this.contactPhone,
      deliveryAddress: this.deliveryAddress,
      advanceAmount: this.paymentMode === 2 ? this.advanceAmount : 0
    };
    this.api.createOrder(payload).subscribe({
      next: order => {
        this.cart.clear();
        if (this.paymentMode === 0) {
          this.api.initiateEsewa(order.id).subscribe({
            next: form => submitEsewaForm(form),
            error: err => { this.error = err.error?.title || 'Could not start eSewa payment.'; this.submitting = false; }
          });
        } else {
          this.submitting = false;
          this.router.navigate(['/orders']);
        }
      },
      error: err => { this.error = err.error?.title || 'Order failed.'; this.submitting = false; }
    });
  }
}
