import { AfterViewInit, Component, ElementRef, OnInit, ViewChild, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { environment } from '../../environments/environment';

declare const google: any;

@Component({
  selector: 'app-auth',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="row justify-content-center py-4">
      <div class="col-md-5 col-lg-4">
        <div class="card p-4 shadow-sm border-0 rounded-4">
          <div class="text-center mb-3">
            <i class="bi bi-basket2-fill text-success fs-1"></i>
            <h3 class="fw-bold mt-1 mb-0">{{ step === 'otp' ? 'Verify Email OTP' : (mode === 'register' ? 'Create Account' : 'Welcome Back') }}</h3>
            <div class="text-muted small">{{ step === 'otp' ? 'Check your inbox for the 6-digit code' : 'Retail 1 kg bags & wholesale sacks' }}</div>
          </div>

          <div *ngIf="error" class="alert alert-danger py-2 small">{{ error }}</div>
          <div *ngIf="info" class="alert alert-success py-2 small">{{ info }}</div>

          <ng-container *ngIf="step === 'form'">
            <div #googleBtn class="d-flex justify-content-center mb-3"></div>
            <div *ngIf="hasGoogle" class="d-flex align-items-center text-muted small mb-3">
              <hr class="flex-grow-1"><span class="px-2">or with email</span><hr class="flex-grow-1">
            </div>

            <div class="mb-2" *ngIf="mode === 'register'">
              <label class="form-label small fw-semibold">Full Name</label>
              <input class="form-control" [(ngModel)]="fullName" placeholder="Your full name">
            </div>
            <div class="mb-2">
              <label class="form-label small fw-semibold">Email</label>
              <input type="email" class="form-control" [(ngModel)]="email" placeholder="you@example.com">
            </div>
            <div class="mb-2" *ngIf="mode === 'register'">
              <label class="form-label small fw-semibold">Phone</label>
              <input class="form-control" [(ngModel)]="phone" placeholder="98XXXXXXXX">
            </div>
            <div class="mb-3">
              <label class="form-label small fw-semibold">Password</label>
              <input type="password" class="form-control" [(ngModel)]="password" placeholder="At least 8 characters">
            </div>
            <button class="btn btn-mill w-100 py-2 fw-semibold mb-2" (click)="submit()">
              {{ mode === 'register' ? 'Register & Send OTP' : 'Sign In' }}
            </button>
            <button class="btn btn-link btn-sm w-100 text-success" (click)="mode = mode === 'register' ? 'login' : 'register'">
              {{ mode === 'register' ? 'Already have an account? Sign in' : 'New here? Create an account' }}
            </button>
          </ng-container>

          <ng-container *ngIf="step === 'otp'">
            <p class="small text-muted text-center">Enter the 6-digit code sent to <b>{{ email }}</b>.</p>
            <input class="form-control text-center fs-3 fw-bold mb-3" maxlength="6" [(ngModel)]="code" placeholder="000000" style="letter-spacing: 8px">
            <button class="btn btn-mill w-100 py-2 fw-semibold mb-2" (click)="verifyOtp()">Verify &amp; Continue</button>
            <button class="btn btn-outline-secondary btn-sm w-100" (click)="resend()">Resend Code</button>
          </ng-container>
        </div>
      </div>
    </div>
  `
})
export class AuthComponent implements OnInit, AfterViewInit {
  private auth = inject(AuthService);
  private router = inject(Router);
  private route = inject(ActivatedRoute);

  @ViewChild('googleBtn') googleBtn?: ElementRef<HTMLDivElement>;
  hasGoogle = !!environment.googleClientId;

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

  ngAfterViewInit() {
    this.initGoogle();
  }

  private initGoogle() {
    if (!environment.googleClientId || !this.googleBtn) return;
    const render = () => {
      if (typeof google === 'undefined' || !google.accounts?.id) {
        setTimeout(render, 250);
        return;
      }
      google.accounts.id.initialize({
        client_id: environment.googleClientId,
        callback: (resp: any) => {
          this.error = '';
          this.auth.googleLogin(resp.credential).subscribe({
            next: r => this.router.navigate([r.user?.role === 'Admin' ? '/admin' : '/']),
            error: e => this.error = e.error?.title || 'Google sign-in failed.'
          });
        }
      });
      google.accounts.id.renderButton(this.googleBtn!.nativeElement, { theme: 'outline', size: 'large', width: 320 });
    };
    render();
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
