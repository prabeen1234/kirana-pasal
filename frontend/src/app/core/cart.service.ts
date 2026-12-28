import { Injectable, computed, signal } from '@angular/core';
import { CartItem, PackSizeDto, ProductDto } from './models';

@Injectable({ providedIn: 'root' })
export class CartService {
  items = signal<CartItem[]>([]);
  count = computed(() => this.items().reduce((s, i) => s + i.quantity, 0));
  totalKg = computed(() => this.items().reduce((s, i) => s + i.pack.weightKg * i.quantity, 0));
  subtotal = computed(() => this.items().reduce((s, i) => s + i.pack.price * i.quantity, 0));

  add(product: ProductDto, pack: PackSizeDto, qty = 1) {
    this.items.update(list => {
      const idx = list.findIndex(x => x.pack.id === pack.id);
      if (idx >= 0) {
        const copy = [...list];
        copy[idx] = { ...copy[idx], quantity: copy[idx].quantity + qty };
        return copy;
      }
      return [...list, { product, pack, quantity: qty }];
    });
  }

  updateQty(packId: string, qty: number) {
    if (qty <= 0) { this.remove(packId); return; }
    this.items.update(list => list.map(i => i.pack.id === packId ? { ...i, quantity: qty } : i));
  }

  remove(packId: string) {
    this.items.update(list => list.filter(i => i.pack.id !== packId));
  }

  clear() { this.items.set([]); }
}
