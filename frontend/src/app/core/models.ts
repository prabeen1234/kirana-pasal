export interface UserDto {
  id: string;
  email: string;
  fullName: string;
  phone?: string;
  address?: string;
  businessName?: string;
  panNumber?: string;
  avatarUrl?: string;
  role: string;
  emailVerified: boolean;
  creditApproved: boolean;
  creditLimit: number;
  creditDays: number;
  ledgerBalance: number;
}

export interface AuthResponse {
  accessToken?: string;
  expiresAt?: string;
  user?: UserDto;
  requiresOtp?: boolean;
  requiresEmailVerification?: boolean;
  message?: string;
}

export interface PackSizeDto {
  id: string;
  weightKg: number;
  label: string;
  price: number;
  pricePerKg: number;
  isWholesale: boolean;
  minOrderQty: number;
  isActive: boolean;
  inStock: boolean;
  maxQuantity: number;
}

export interface PriceTierDto {
  id: string;
  label: string;
  minQuantity?: number;
  minTotalKg?: number;
  discountPercent: number;
}

export interface ProductDto {
  id: string;
  name: string;
  slug: string;
  nepaliName?: string;
  description?: string;
  category?: string;
  imageUrl?: string;
  stockKg: number;
  lowStockThresholdKg: number;
  isActive: boolean;
  lowStock: boolean;
  packs: PackSizeDto[];
  tiers: PriceTierDto[];
}

export interface CartItem {
  product: ProductDto;
  pack: PackSizeDto;
  quantity: number;
}

export interface DispatchDto {
  deliveryMode: number;
  vehicleNumber?: string;
  vehicleType?: string;
  driverName?: string;
  driverPhone?: string;
  dispatchedAt: string;
  estimatedArrival?: string;
  transportCompany?: string;
  gatePassNumber?: string;
  weighbridgeSlipRef?: string;
  notes?: string;
}

export interface OrderItemDto {
  id: string;
  productName: string;
  packLabel: string;
  weightKg: number;
  quantity: number;
  unitListPrice: number;
  discountPercent: number;
  unitPrice: number;
  lineTotal: number;
}

export interface OrderDto {
  id: string;
  orderNumber: string;
  userId: string;
  customerName?: string;
  customerEmail?: string;
  status: string;
  paymentMode: string;
  paymentStatus: string;
  deliveryMode: string;
  subtotal: number;
  discountTotal: number;
  deliveryCharge: number;
  taxAmount: number;
  total: number;
  paidAmount: number;
  balance: number;
  totalWeightKg: number;
  isBulk: boolean;
  dueDate?: string;
  deliveryAddress?: string;
  contactName: string;
  contactPhone: string;
  createdAt: string;
  items: OrderItemDto[];
  dispatch?: DispatchDto;
}

export interface LedgerSummaryDto {
  userId: string;
  customerName: string;
  email: string;
  phone?: string;
  totalPurchased: number;
  totalPaid: number;
  balance: number;
  creditLimit: number;
  availableCredit: number;
  creditApproved: boolean;
  creditDays: number;
  overdueAmount: number;
  nextDueDate?: string;
  openOrders: number;
}

export interface LedgerEntryDto {
  id: string;
  type: string;
  amount: number;
  balanceAfter: number;
  description: string;
  orderNumber?: string;
  createdAt: string;
}

export interface EsewaFormData {
  formUrl: string;
  fields: Record<string, string>;
}

export interface PagedResult<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}
