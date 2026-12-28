import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../core/api.service';
import { CartService } from '../core/cart.service';
import { PackSizeDto, ProductDto } from '../core/models';

@Component({
  selector: 'app-shop',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="hero-banner p-4 p-md-5 mb-4">
      <div class="row align-items-center">
        <div class="col-lg-8">
          <h1 class="fw-bold mb-2">Fresh From the Mill — Retail &amp; Wholesale</h1>
          <p class="mb-3 opacity-90">Order a single <strong>5 kg bag</strong> for home or <strong>50 kg sacks / quintals</strong> for your store. Live stock, wholesale tier discounts, eSewa, COD &amp; Khata credit.</p>
          <div class="input-group" style="max-width: 440px">
            <input class="form-control" [(ngModel)]="search" (keyup.enter)="load()" placeholder="Search rice (e.g. Basmati, Mansuli, Jeera)...">
            <button class="btn btn-warning fw-semibold" (click)="load()">Search</button>
          </div>
        </div>
      </div>
    </div>

    <div *ngIf="toast" class="alert alert-success py-2">{{ toast }}</div>

    <div class="row g-3" *ngIf="!loading; else skeleton">
      <div class="col-md-6 col-lg-4" *ngFor="let p of products">
        <div class="card card-product h-100 p-3">
          <div class="d-flex justify-content-between align-items-start mb-1">
            <div>
              <h5 class="fw-bold mb-0">{{ p.name }}</h5>
              <div class="text-muted small">{{ p.nepaliName }}</div>
            </div>
            <span class="badge bg-light text-dark border">{{ p.category }}</span>
          </div>
          <p class="text-muted small mb-2">{{ p.description }}</p>

          <div class="mb-2">
            <div class="small text-muted mb-1">Select pack size:</div>
            <div class="d-flex flex-wrap gap-1">
              <button *ngFor="let k of p.packs" class="pack-btn" [class.active]="selected(p).id === k.id" (click)="selectPack(p.id, k)">
                {{ k.label }}
              </button>
            </div>
          </div>

          <ng-container *ngIf="selected(p) as k">
            <div class="d-flex align-items-baseline justify-content-between mt-auto pt-2 border-top">
              <div>
                <div class="fs-5 fw-bold text-success">Rs. {{ k.price | number:'1.0-0' }}</div>
                <div class="small text-muted">Rs. {{ k.pricePerKg | number:'1.0-1' }}/kg
                  <span *ngIf="k.isWholesale" class="badge bg-warning text-dark ms-1">Wholesale</span>
                </div>
              </div>
              <div class="text-end">
                <div class="small" [class.text-success]="k.inStock" [class.text-danger]="!k.inStock">
                  {{ k.inStock ? (p.stockKg | number:'1.0-0') + ' kg in stock' : 'Out of stock' }}
                </div>
                <button class="btn btn-mill btn-sm mt-1" [disabled]="!k.inStock" (click)="addToCart(p, k)">
                  <i class="bi bi-plus-circle"></i> Add to Cart
                </button>
              </div>
            </div>
            <div *ngIf="p.tiers.length" class="mt-2 small text-muted">
              <i class="bi bi-tags"></i> {{ p.tiers[0].label }}
            </div>
          </ng-container>
        </div>
      </div>
    </div>

    <ng-template #skeleton>
      <div class="text-center py-5 text-muted">Loading rice catalog...</div>
    </ng-template>
  `
})
export class ShopComponent implements OnInit {
  private api = inject(ApiService);
  private cart = inject(CartService);
  products: ProductDto[] = [];
  selectedMap: Record<string, PackSizeDto> = {};
  search = '';
  loading = true;
  toast = '';

  ngOnInit() { this.load(); }

  load() {
    this.loading = true;
    this.api.getProducts(this.search).subscribe({
      next: list => {
        this.products = list;
        for (const p of list) {
          const def = p.packs.find(k => k.weightKg === 5) ?? p.packs[0];
          if (def && !this.selectedMap[p.id]) this.selectedMap[p.id] = def;
        }
        this.loading = false;
      },
      error: () => this.loading = false
    });
  }

  selectPack(productId: string, pack: PackSizeDto) { this.selectedMap[productId] = pack; }
  selected(p: ProductDto): PackSizeDto { return this.selectedMap[p.id] ?? p.packs[0]; }

  addToCart(p: ProductDto, k: PackSizeDto) {
    this.cart.add(p, k, 1);
    this.toast = `Added ${p.name} (${k.label}) to cart.`;
    setTimeout(() => this.toast = '', 2500);
  }
}
