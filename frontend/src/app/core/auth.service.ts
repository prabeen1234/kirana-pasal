import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { tap } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthResponse, UserDto } from './models';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private http = inject(HttpClient);
  private tokenKey = 'rm_token';
  private userKey = 'rm_user';

  accessToken = signal<string | null>(localStorage.getItem(this.tokenKey));
  user = signal<UserDto | null>(JSON.parse(localStorage.getItem(this.userKey) || 'null'));
  isAdmin = computed(() => this.user()?.role === 'Admin');

  private store(res: AuthResponse) {
    if (res.accessToken && res.user) {
      localStorage.setItem(this.tokenKey, res.accessToken);
      localStorage.setItem(this.userKey, JSON.stringify(res.user));
      this.accessToken.set(res.accessToken);
      this.user.set(res.user);
    }
  }

  login(email: string, password: string) {
    return this.http.post<AuthResponse>(`${environment.apiUrl}/api/auth/login`, { email, password }, { withCredentials: true })
      .pipe(tap(r => this.store(r)));
  }

  register(fullName: string, email: string, phone: string, password: string) {
    return this.http.post<AuthResponse>(`${environment.apiUrl}/api/auth/register`, { fullName, email, phone, password });
  }

  verifyEmail(email: string, code: string) {
    return this.http.post<AuthResponse>(`${environment.apiUrl}/api/auth/verify-email`, { email, code }, { withCredentials: true })
      .pipe(tap(r => this.store(r)));
  }

  googleLogin(idToken: string) {
    return this.http.post<AuthResponse>(`${environment.apiUrl}/api/auth/google`, { idToken }, { withCredentials: true })
      .pipe(tap(r => this.store(r)));
  }

  resendOtp(email: string, purpose: number) {
    return this.http.post(`${environment.apiUrl}/api/auth/resend-otp`, { email, purpose });
  }

  logout() {
    this.http.post(`${environment.apiUrl}/api/auth/logout`, {}, { withCredentials: true }).subscribe({ error: () => {} });
    localStorage.removeItem(this.tokenKey);
    localStorage.removeItem(this.userKey);
    this.accessToken.set(null);
    this.user.set(null);
  }
}
