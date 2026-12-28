import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../core/auth.service';

@Component({
  selector: 'app-auth',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="row justify-content-center py-4">
      <div class="col-md-5">
        <div class="card p-4 shadow-sm border-0">
          <h3 class="fw-bold mb-3">{{ step === 'otp' ? 'Verify Email OTP' : (mode === 'register' ? 'Create Account' : 'Sign In') }}</h3>
          <div *ngIf="error" class="alert alert-danger py-2 small">{{ error }}</div>
          <div *ngIf="info" class="alert alert-success py-2 small">{{ info }}</div>

          <ng-container *ngIf="step === 'form'">
            <div class="mb-2" *ngIf="mode === 'register'">
              <label class="form-label small">Full Name</label>
              <input class="form-control" [(ngModel)]="fullName">
            </div>
            <div class="mb-2">
              <label class="form-label small">Email</label>
              <input type="email" class="form-control" [(ngModel)]="email">
            </div>
            <div class="mb-2" *ngIf="mode === 'register'">
              <label class="form-label small">Phone</label>
              <input class="form-control" [(ngModel)]="phone">
            </div>
            <div class="mb-3">
              <label class="form-label small">Password</label>
              <input type="password" class="form-control" [(ngModel)]="password">
            </div>
            <button class="btn btn-mill w-100 mb-2" (click)="submit()">{{ mode === 'register' ? 'Register & Send OTP' : 'Sign In' }}</button>
            <button class="btn btn-link btn-sm w-100" (click)="mode = mode === 'register' ? 'login' : 'register'">
              {{ mode === 'register' ? 'Already have an account? Sign in' : 'Need an account? Register' }}
            </button>
          </ng-container>

          <ng-container *ngIf="step === 'otp'">
            <p class="small text-muted">Enter the 6-digit code sent to <b>{{ email }}</b>.</p>
            <input class="form-control text-center fs-4 mb-3" maxlength="6" [(ngModel)]="code" placeholder="000000">
            <button class="btn btn-mill w-100 mb-2" (click)="verifyOtp()">Verify &amp; Continue</button>
            <button class="btn btn-outline-secondary btn-sm w-100" (click)="resend()">Resend Code</button>
          </ng-container>
        </div>
      </div>
    </div>
  `
})
export class AuthComponent implements OnInit {
  private auth = inject(AuthService);
  private router = inject(Router);
  private route = inject(ActivatedRoute);

  mode: 'login' | 'register' = 'login';
  step: 'form' | 'otp' = 'form';
  fullName = '';
  email = '';
  phone = '';
  password = '';
  code = '';
  error = '';
  info = '';

  ngOnInit() {
    if (this.route.snapshot.data['mode'] === 'register') this.mode = 'register';
  }

  submit() {
    this.error = ''; this.info = '';
    if (this.mode === 'register') {
      this.auth.register(this.fullName, this.email, this.phone, this.password).subscribe({
        next: r => { this.info = r.message || 'Code sent.'; this.step = 'otp'; },
        error: e => this.error = e.error?.title || 'Registration failed.'
      });
    } else {
      this.auth.login(this.email, this.password).subscribe({
        next: r => {
          if (r.requiresEmailVerification) { this.info = r.message || 'Verify your email.'; this.step = 'otp'; }
          else this.router.navigate([r.user?.role === 'Admin' ? '/admin' : '/']);
        },
        error: e => this.error = e.error?.title || 'Sign in failed.'
      });
    }
  }

  verifyOtp() {
    this.error = '';
    this.auth.verifyEmail(this.email, this.code).subscribe({
      next: () => this.router.navigate(['/']),
      error: e => this.error = e.error?.title || 'Invalid code.'
    });
  }

  resend() {
    this.auth.resendOtp(this.email, 0).subscribe({
      next: () => this.info = 'A new code was sent if the account exists.',
      error: e => this.error = e.error?.title || 'Please wait before resending.'
    });
  }
}
