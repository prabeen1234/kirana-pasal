import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../core/api.service';
import { CartService } from '../core/cart.service';
import { PackSizeDto, ProductDto } from '../core/models';
import { environment } from '../../environments/environment';

@Component({
  selector: 'app-shop',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <!-- Hero Section -->
    <section class="hero-banner p-4 p-md-5 mb-4 shadow-sm">
      <div class="row align-items-center g-4">
        <div class="col-lg-8">
          <span class="badge bg-warning text-dark fw-semibold mb-2 px-3 py-2">
            <i class="bi bi-patch-check-fill me-1"></i> Direct From Our Mill to Your Kitchen &amp; Store
          </span>
          <h1 class="display-6 fw-bold mb-2">Premium Nepali Rice — Retail &amp; Wholesale</h1>
          <p class="lead fs-6 mb-4 opacity-90">
            Buy a single <strong>5 kg bag</strong> for home or order <strong>50 kg sacks / quintals</strong> with automatic wholesale discounts.
            Pay via <strong>eSewa</strong>, <strong>Cash on Delivery</strong>, or approved <strong>Khata Credit</strong>.
          </p>
          <div class="input-group input-group-lg shadow-sm" style="max-width: 500px">
            <input class="form-control border-0 fs-6" [(ngModel)]="search" (keyup.enter)="load()" placeholder="Search rice (Basmati, Mansuli, Jeera Masino)...">
            <button class="btn btn-warning fw-semibold px-4" (click)="load()"><i class="bi bi-search"></i> Search</button>
          </div>
        </div>
        <div class="col-lg-4 d-none d-lg-block">
          <div class="bg-white bg-opacity-10 rounded-4 p-4 border border-white border-opacity-25">
            <div class="d-flex align-items-center gap-3 mb-3">
              <i class="bi bi-truck fs-3 text-warning"></i>
              <div><div class="fw-semibold">Live Dispatch Tracking</div><div class="small opacity-75">Vehicle No. &amp; driver phone</div></div>
            </div>
            <div class="d-flex align-items-center gap-3 mb-3">
              <i class="bi bi-wallet2 fs-3 text-warning"></i>
              <div><div class="fw-semibold">Flexible Payments</div><div class="small opacity-75">eSewa, COD &amp; Udharo Khata</div></div>
            </div>
            <div class="d-flex align-items-center gap-3">
              <i class="bi bi-file-earmark-pdf fs-3 text-warning"></i>
              <div><div class="fw-semibold">Instant PDF Invoices</div><div class="small opacity-75">Sent automatically by email</div></div>
            </div>
          </div>
        </div>
      </div>
    </section>

    <!-- Category Filter Chips -->
    <div class="d-flex flex-wrap align-items-center gap-2 mb-4" *ngIf="categories.length > 1">
      <button class="btn btn-sm rounded-pill" [class.btn-mill]="!activeCategory" [class.btn-outline-secondary]="activeCategory" (click)="activeCategory=''">All Varieties</button>
      <button *ngFor="let c of categories" class="btn btn-sm rounded-pill"
              [class.btn-mill]="activeCategory===c" [class.btn-outline-secondary]="activeCategory!==c" (click)="activeCategory=c">{{ c }}</button>
    </div>

    <div *ngIf="toast" class="alert alert-success py-2 shadow-sm"><i class="bi bi-check-circle me-1"></i>{{ toast }}</div>

    <!-- Product Grid -->
    <div class="row g-4" *ngIf="!loading; else skeleton">
      <div class="col-md-6 col-lg-4" *ngFor="let p of filtered">
        <div class="card card-product h-100 overflow-hidden bg-white">
          <div class="position-relative" style="height: 190px; background: linear-gradient(135deg, #ecfdf5 0%, #fef3c7 100%);">
            <img *ngIf="p.imageUrl" [src]="imageSrc(p.imageUrl)" [alt]="p.name" class="w-100 h-100" style="object-fit: cover;">
            <div *ngIf="!p.imageUrl" class="w-100 h-100 d-flex flex-column align-items-center justify-content-center text-success opacity-75">
              <i class="bi bi-basket2-fill" style="font-size: 3.2rem"></i>
              <span class="small fw-semibold mt-1">{{ p.name }}</span>
            </div>
            <span class="badge bg-white text-dark shadow-sm position-absolute top-0 end-0 m-2">{{ p.category }}</span>
            <span *ngIf="p.stockKg <= p.lowStockThresholdKg && p.stockKg > 0" class="badge bg-warning text-dark position-absolute top-0 start-0 m-2">Low Stock</span>
          </div>

          <div class="p-3 d-flex flex-column flex-grow-1">
            <div class="mb-2">
              <h5 class="fw-bold mb-0">{{ p.name }}</h5>
              <div class="text-muted small">{{ p.nepaliName }}</div>
            </div>
            <p class="text-muted small mb-3">{{ p.description }}</p>

            <div class="mb-3">
              <div class="small text-muted fw-semibold mb-1">Choose pack size:</div>
              <div class="d-flex flex-wrap gap-1">
                <button *ngFor="let k of p.packs" class="pack-btn" [class.active]="selected(p).id === k.id" (click)="selectPack(p.id, k)">
                  {{ k.label }}
                </button>
              </div>
            </div>

            <ng-container *ngIf="selected(p) as k">
              <div class="d-flex align-items-end justify-content-between mt-auto pt-3 border-top">
                <div>
                  <div class="fs-4 fw-bold text-success lh-1">Rs. {{ k.price | number:'1.0-0' }}</div>
                  <div class="small text-muted mt-1">
                    Rs. {{ k.pricePerKg | number:'1.0-1' }}/kg
                    <span *ngIf="k.isWholesale" class="badge bg-warning text-dark ms-1">Wholesale</span>
                  </div>
                </div>
                <div class="text-end">
                  <div class="small mb-1" [class.text-success]="k.inStock" [class.text-danger]="!k.inStock">
                    {{ k.inStock ? (p.stockKg | number:'1.0-0') + ' kg left' : 'Out of stock' }}
                  </div>
                  <button class="btn btn-mill btn-sm px-3" [disabled]="!k.inStock" (click)="addToCart(p, k)">
                    <i class="bi bi-cart-plus me-1"></i> Add
                  </button>
                </div>
              </div>
              <div *ngIf="p.tiers.length" class="mt-2 small text-success bg-success bg-opacity-10 rounded px-2 py-1">
                <i class="bi bi-tags-fill me-1"></i> {{ p.tiers[0].label }}
              </div>
            </ng-container>
          </div>
        </div>
      </div>
    </div>

    <ng-template #skeleton>
      <div class="text-center py-5 text-muted">
        <div class="spinner-border text-success mb-2"></div>
        <div>Loading rice varieties...</div>
      </div>
    </ng-template>
  `
})
export class ShopComponent implements OnInit {
  private api = inject(ApiService);
  private cart = inject(CartService);
  products: ProductDto[] = [];
  selectedMap: Record<string, PackSizeDto> = {};
  search = '';
  activeCategory = '';
  loading = true;
  toast = '';

  get categories(): string[] {
    return [...new Set(this.products.map(p => p.category).filter((c): c is string => !!c))];
  }

  get filtered(): ProductDto[] {
    return this.activeCategory ? this.products.filter(p => p.category === this.activeCategory) : this.products;
  }

  imageSrc(url: string) {
    return url.startsWith('http') ? url : environment.apiUrl + url;
  }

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
