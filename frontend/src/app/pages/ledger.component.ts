import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ApiService, submitEsewaForm } from '../core/api.service';
import { LedgerEntryDto, LedgerSummaryDto } from '../core/models';

@Component({
  selector: 'app-ledger',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="d-flex justify-content-between align-items-center mb-3">
      <h2 class="fw-bold mb-0">My Khata (Account Ledger)</h2>
      <button *ngIf="summary && summary.balance > 0" class="btn btn-mill" (click)="payDue()">
        Pay Due Balance via eSewa (Rs. {{ summary.balance | number:'1.0-0' }})
      </button>
    </div>

    <div class="row g-3 mb-4" *ngIf="summary">
      <div class="col-md-4"><div class="card stat-card p-3"><div class="small text-muted">Total Purchased</div><div class="fs-4 fw-bold">Rs. {{ summary.totalPurchased | number:'1.0-0' }}</div></div></div>
      <div class="col-md-4"><div class="card stat-card p-3"><div class="small text-muted">Total Paid</div><div class="fs-4 fw-bold text-success">Rs. {{ summary.totalPaid | number:'1.0-0' }}</div></div></div>
      <div class="col-md-4"><div class="card stat-card p-3"><div class="small text-muted">Remaining Due</div><div class="fs-4 fw-bold text-danger">Rs. {{ summary.balance | number:'1.0-0' }}</div></div></div>
    </div>

    <div class="card p-3">
      <table class="table table-sm align-middle mb-0">
        <thead><tr><th>Date</th><th>Description</th><th class="text-end">Debit</th><th class="text-end">Credit</th><th class="text-end">Balance</th></tr></thead>
        <tbody>
          <tr *ngFor="let e of entries">
            <td class="small text-muted">{{ e.createdAt | date:'yyyy-MM-dd' }}</td>
            <td>{{ e.description }}</td>
            <td class="text-end text-danger">{{ e.type === 'Debit' ? ('Rs. ' + (e.amount | number:'1.0-0')) : '' }}</td>
            <td class="text-end text-success">{{ e.type === 'Credit' ? ('Rs. ' + (e.amount | number:'1.0-0')) : '' }}</td>
            <td class="text-end fw-semibold">Rs. {{ e.balanceAfter | number:'1.0-0' }}</td>
          </tr>
        </tbody>
      </table>
    </div>
  `
})
export class LedgerComponent implements OnInit {
  private api = inject(ApiService);
  summary?: LedgerSummaryDto;
  entries: LedgerEntryDto[] = [];

  ngOnInit() {
    this.api.ledgerSummary().subscribe(s => this.summary = s);
    this.api.ledgerEntries().subscribe(r => this.entries = r.items);
  }

  payDue() {
    if (!this.summary || this.summary.balance <= 0) return;
    this.api.initiateEsewa(undefined, this.summary.balance).subscribe(form => submitEsewaForm(form));
  }
}
