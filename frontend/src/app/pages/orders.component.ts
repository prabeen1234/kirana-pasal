import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ApiService, submitEsewaForm } from '../core/api.service';
import { OrderDto } from '../core/models';

@Component({
  selector: 'app-orders',
  standalone: true,
  imports: [CommonModule],
  template: `
    <h2 class="fw-bold mb-3">My Orders &amp; Live Dispatch</h2>
    <div *ngIf="!orders.length" class="card p-4 text-center text-muted">No orders yet.</div>
    <div class="card p-3 mb-3" *ngFor="let o of orders">
      <div class="d-flex flex-wrap justify-content-between align-items-center mb-2">
        <div>
          <span class="fw-bold">{{ o.orderNumber }}</span>
          <span class="badge bg-success ms-2">{{ o.status }}</span>
          <span class="badge bg-light text-dark border ms-1">{{ o.paymentMode }} &middot; {{ o.paymentStatus }}</span>
        </div>
        <div class="fw-bold">Rs. {{ o.total | number:'1.0-0' }} ({{ o.totalWeightKg }} kg)</div>
      </div>
      <div class="small text-muted mb-2">
        <span *ngFor="let i of o.items; let last = last">{{ i.productName }} {{ i.packLabel }} &times; {{ i.quantity }}<span *ngIf="!last">, </span></span>
      </div>
      <div *ngIf="o.dispatch" class="alert alert-success py-2 px-3 small mb-2">
        <strong>Dispatched:</strong> Vehicle <b>{{ o.dispatch.vehicleNumber || '-' }}</b>
        &middot; Driver <b>{{ o.dispatch.driverName || '-' }}</b>
        <a *ngIf="o.dispatch.driverPhone" [href]="'tel:' + o.dispatch.driverPhone" class="ms-2 fw-semibold">{{ o.dispatch.driverPhone }}</a>
        <span *ngIf="o.dispatch.gatePassNumber" class="ms-2">&middot; Gate Pass: {{ o.dispatch.gatePassNumber }}</span>
      </div>
      <div class="d-flex flex-wrap gap-2">
        <a class="btn btn-sm btn-outline-success" [href]="api.invoiceUrl(o.id)" target="_blank"><i class="bi bi-file-pdf"></i> PDF Invoice</a>
        <button *ngIf="o.balance > 0 && o.status !== 'Cancelled'" class="btn btn-sm btn-mill" (click)="payBalance(o)">
          Pay Due (Rs. {{ o.balance | number:'1.0-0' }}) via eSewa
        </button>
      </div>
    </div>
  `
})
export class OrdersComponent implements OnInit {
  api = inject(ApiService);
  orders: OrderDto[] = [];

  ngOnInit() {
    this.api.myOrders().subscribe(list => this.orders = list);
  }

  payBalance(o: OrderDto) {
    this.api.initiateEsewa(o.id, o.balance).subscribe(form => submitEsewaForm(form));
  }
}
