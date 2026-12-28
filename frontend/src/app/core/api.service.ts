import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { environment } from '../../environments/environment';
import { EsewaFormData, LedgerEntryDto, LedgerSummaryDto, OrderDto, PagedResult, ProductDto } from './models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private http = inject(HttpClient);
  private base = environment.apiUrl;

  getSettings() { return this.http.get<Record<string, string>>(`${this.base}/api/catalog/settings`); }
  getProducts(search?: string) {
    const q = search ? `?search=${encodeURIComponent(search)}` : '';
    return this.http.get<ProductDto[]>(`${this.base}/api/catalog/products${q}`);
  }

  createOrder(payload: any) { return this.http.post<OrderDto>(`${this.base}/api/orders`, payload); }
  myOrders(tab = '') { return this.http.get<OrderDto[]>(`${this.base}/api/orders/mine${tab ? `?tab=${tab}` : ''}`); }
  invoiceUrl(orderId: string) { return `${this.base}/api/orders/${orderId}/invoice`; }

  initiateEsewa(orderId?: string, amount?: number) {
    return this.http.post<EsewaFormData>(`${this.base}/api/payments/esewa/initiate`, { orderId, amount });
  }
  verifyEsewa(data: string) { return this.http.post<any>(`${this.base}/api/payments/esewa/verify`, { data }); }
  esewaFailure(transactionUuid?: string) { return this.http.post<any>(`${this.base}/api/payments/esewa/failure`, { transactionUuid }); }

  ledgerSummary() { return this.http.get<LedgerSummaryDto>(`${this.base}/api/ledger/summary`); }
  ledgerEntries() { return this.http.get<PagedResult<LedgerEntryDto>>(`${this.base}/api/ledger/entries`); }

  // Admin
  adminAnalytics() { return this.http.get<any>(`${this.base}/api/admin/analytics`); }
  adminOrders() { return this.http.get<PagedResult<OrderDto>>(`${this.base}/api/admin/orders`); }
  adminDispatch(orderId: string, body: any) { return this.http.post<OrderDto>(`${this.base}/api/admin/orders/${orderId}/dispatch`, body); }
  adminCollectCash(orderId: string, amount?: number) { return this.http.post(`${this.base}/api/admin/orders/${orderId}/collect-cash`, { amount }); }
  adminLedgerClients() { return this.http.get<PagedResult<LedgerSummaryDto>>(`${this.base}/api/admin/ledger/clients`); }
  adminManualPayment(body: any) { return this.http.post(`${this.base}/api/admin/payments/manual`, body); }
  adminUploadLogo(file: File) {
    const fd = new FormData();
    fd.append('file', file);
    return this.http.post<Record<string, string>>(`${this.base}/api/admin/settings/logo`, fd);
  }
  adminProducts() { return this.http.get<ProductDto[]>(`${this.base}/api/admin/products`); }
  adminUploadProductImage(productId: string, file: File) {
    const fd = new FormData();
    fd.append('file', file);
    return this.http.post<ProductDto>(`${this.base}/api/admin/products/${productId}/image`, fd);
  }
  adminRestock(productId: string, changeKg: number, reason: string) {
    return this.http.post<ProductDto>(`${this.base}/api/admin/products/${productId}/restock`, { changeKg, reason });
  }
  uploadReceipt(file: File, orderId?: string) {
    const fd = new FormData();
    fd.append('file', file);
    fd.append('category', '3'); // PaymentReceipt
    if (orderId) fd.append('orderId', orderId);
    return this.http.post<any>(`${this.base}/api/files/upload`, fd);
  }
}

export function submitEsewaForm(form: EsewaFormData) {
  const el = document.createElement('form');
  el.method = 'POST';
  el.action = form.formUrl;
  Object.entries(form.fields).forEach(([k, v]) => {
    const input = document.createElement('input');
    input.type = 'hidden';
    input.name = k;
    input.value = v;
    el.appendChild(input);
  });
  document.body.appendChild(el);
  el.submit();
}
