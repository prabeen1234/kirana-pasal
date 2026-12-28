import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { LedgerSummaryDto, OrderDto } from '../../core/models';

@Component({
  selector: 'app-admin',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="d-flex flex-wrap justify-content-between align-items-center mb-3">
      <h2 class="fw-bold mb-0">Admin Portal</h2>
      <div class="btn-group btn-group-sm">
        <button class="btn" [class.btn-mill]="tab==='overview'" [class.btn-outline-success]="tab!=='overview'" (click)="tab='overview'">Analytics</button>
        <button class="btn" [class.btn-mill]="tab==='orders'" [class.btn-outline-success]="tab!=='orders'" (click)="tab='orders'">Orders &amp; Dispatch</button>
        <button class="btn" [class.btn-mill]="tab==='ledger'" [class.btn-outline-success]="tab!=='ledger'" (click)="tab='ledger'">Credit / Khata</button>
        <button class="btn" [class.btn-mill]="tab==='branding'" [class.btn-outline-success]="tab!=='branding'" (click)="tab='branding'">Logo &amp; Settings</button>
      </div>
    </div>

    <div *ngIf="msg" class="alert alert-success py-2 small">{{ msg }}</div>

    <!-- Analytics -->
    <div *ngIf="tab==='overview' && analytics" class="row g-3">
      <div class="col-md-3"><div class="card stat-card p-3"><div class="small text-muted">Sales Today</div><div class="fs-4 fw-bold">Rs. {{ analytics.salesToday | number:'1.0-0' }}</div></div></div>
      <div class="col-md-3"><div class="card stat-card p-3"><div class="small text-muted">Sales This Month</div><div class="fs-4 fw-bold">Rs. {{ analytics.salesThisMonth | number:'1.0-0' }}</div></div></div>
      <div class="col-md-3"><div class="card stat-card p-3"><div class="small text-muted">Pending Credit</div><div class="fs-4 fw-bold text-danger">Rs. {{ analytics.pendingCredit | number:'1.0-0' }}</div></div></div>
      <div class="col-md-3"><div class="card stat-card p-3"><div class="small text-muted">Dispatched (Month)</div><div class="fs-4 fw-bold text-success">{{ analytics.kgDispatchedThisMonth | number:'1.0-0' }} kg</div></div></div>
    </div>

    <!-- Orders & Dispatch -->
    <div *ngIf="tab==='orders'" class="card p-3">
      <div *ngFor="let o of orders" class="border-bottom py-3">
        <div class="d-flex flex-wrap justify-content-between align-items-center">
          <div>
            <strong>{{ o.orderNumber }}</strong> — {{ o.customerName }} ({{ o.totalWeightKg }} kg)
            <span class="badge bg-success ms-2">{{ o.status }}</span>
            <span class="badge bg-light text-dark border ms-1">{{ o.paymentMode }} / {{ o.paymentStatus }}</span>
          </div>
          <div class="d-flex gap-2">
            <button *ngIf="o.balance > 0 && o.status !== 'Cancelled'" class="btn btn-sm btn-outline-success" (click)="collectCash(o)">Mark Cash Collected</button>
            <button *ngIf="o.status !== 'Cancelled' && o.status !== 'Delivered'" class="btn btn-sm btn-mill" (click)="selectedOrder = o">Assign Dispatch</button>
          </div>
        </div>
        <div *ngIf="selectedOrder?.id === o.id" class="row g-2 mt-2 p-2 bg-light rounded">
          <div class="col-md-3"><input class="form-control form-control-sm" [(ngModel)]="dispatch.vehicleNumber" placeholder="Vehicle No. (Ba 2 Kha 1234)"></div>
          <div class="col-md-3"><input class="form-control form-control-sm" [(ngModel)]="dispatch.driverName" placeholder="Driver Name"></div>
          <div class="col-md-3"><input class="form-control form-control-sm" [(ngModel)]="dispatch.driverPhone" placeholder="Driver Phone"></div>
          <div class="col-md-3"><button class="btn btn-sm btn-mill w-100" (click)="saveDispatch(o)">Save &amp; Dispatch</button></div>
        </div>
      </div>
    </div>

    <!-- Credit / Khata -->
    <div *ngIf="tab==='ledger'" class="card p-3">
      <table class="table table-sm align-middle mb-0">
        <thead><tr><th>Buyer</th><th>Phone</th><th class="text-end">Purchased</th><th class="text-end">Paid</th><th class="text-end">Due Balance</th><th>Action</th></tr></thead>
        <tbody>
          <tr *ngFor="let c of clients">
            <td class="fw-semibold">{{ c.customerName }}</td>
            <td class="small">{{ c.phone || '-' }}</td>
            <td class="text-end">Rs. {{ c.totalPurchased | number:'1.0-0' }}</td>
            <td class="text-end text-success">Rs. {{ c.totalPaid | number:'1.0-0' }}</td>
            <td class="text-end text-danger fw-bold">Rs. {{ c.balance | number:'1.0-0' }}</td>
            <td><button *ngIf="c.balance > 0" class="btn btn-sm btn-outline-success" (click)="recordCash(c)">Log Payment</button></td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- Branding / Logo -->
    <div *ngIf="tab==='branding'" class="card p-4" style="max-width: 520px">
      <h5 class="fw-bold mb-2">Upload Mill Logo</h5>
      <p class="small text-muted">Appears in the navbar and on every PDF Invoice, Delivery Challan, and Receipt.</p>
      <input type="file" class="form-control" accept="image/png,image/jpeg,image/webp" (change)="uploadLogo($event)">
    </div>
  `
})
export class AdminComponent implements OnInit {
  private api = inject(ApiService);
  tab: 'overview' | 'orders' | 'ledger' | 'branding' = 'overview';
  analytics: any;
  orders: OrderDto[] = [];
  clients: LedgerSummaryDto[] = [];
  selectedOrder?: OrderDto;
  dispatch = { deliveryMode: 2, vehicleNumber: '', driverName: '', driverPhone: '', vehicleType: 'Truck' };
  msg = '';

  ngOnInit() {
    this.api.adminAnalytics().subscribe(a => this.analytics = a);
    this.api.adminOrders().subscribe(r => this.orders = r.items);
    this.api.adminLedgerClients().subscribe(r => this.clients = r.items);
  }

  saveDispatch(o: OrderDto) {
    this.api.adminDispatch(o.id, this.dispatch).subscribe(() => {
      this.msg = `Dispatched ${o.orderNumber} with vehicle ${this.dispatch.vehicleNumber}.`;
      this.selectedOrder = undefined;
      this.api.adminOrders().subscribe(r => this.orders = r.items);
    });
  }

  collectCash(o: OrderDto) {
    this.api.adminCollectCash(o.id, o.balance).subscribe(() => {
      this.msg = `Cash collected for ${o.orderNumber}.`;
      this.api.adminOrders().subscribe(r => this.orders = r.items);
    });
  }

  recordCash(c: LedgerSummaryDto) {
    this.api.adminManualPayment({ userId: c.userId, method: 1, amount: c.balance, note: 'Offline cash settlement' }).subscribe(() => {
      this.msg = `Recorded payment for ${c.customerName}.`;
      this.api.adminLedgerClients().subscribe(r => this.clients = r.items);
    });
  }

  uploadLogo(e: Event) {
    const file = (e.target as HTMLInputElement).files?.[0];
    if (!file) return;
    this.api.adminUploadLogo(file).subscribe(() => this.msg = 'Mill logo updated successfully.');
  }
}
