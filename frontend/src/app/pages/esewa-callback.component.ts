import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';

@Component({
  selector: 'app-esewa-callback',
  standalone: true,
  imports: [CommonModule, RouterLink],
  template: `
    <div class="row justify-content-center py-5">
      <div class="col-md-6">
        <div class="card p-4 text-center shadow-sm border-0">
          <h3 class="fw-bold mb-2">{{ status === 'COMPLETE' ? 'Payment Successful' : 'Payment Status' }}</h3>
          <p class="text-muted">{{ message }}</p>
          <div class="d-flex justify-content-center gap-2 mt-3">
            <a routerLink="/orders" class="btn btn-mill">View My Orders</a>
            <a routerLink="/ledger" class="btn btn-outline-success">View Khata</a>
          </div>
        </div>
      </div>
    </div>
  `
})
export class EsewaCallbackComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private api = inject(ApiService);
  status = 'PENDING';
  message = 'Verifying your payment with eSewa...';

  ngOnInit() {
    const data = this.route.snapshot.queryParamMap.get('data');
    if (data) {
      this.api.verifyEsewa(data).subscribe({
        next: res => { this.status = res.status; this.message = res.message; },
        error: err => { this.status = 'FAILED'; this.message = err.error?.title || 'Verification failed.'; }
      });
    } else {
      const uuid = this.route.snapshot.queryParamMap.get('transaction_uuid') || undefined;
      this.api.esewaFailure(uuid).subscribe({
        next: res => { this.status = res.status; this.message = res.message; },
        error: () => { this.status = 'FAILED'; this.message = 'Payment was cancelled.'; }
      });
    }
  }
}
