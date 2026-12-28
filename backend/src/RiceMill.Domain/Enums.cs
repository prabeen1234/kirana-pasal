namespace RiceMill.Domain;

public enum UserRole { Buyer = 0, Staff = 1, Admin = 2 }
public enum OtpPurpose { EmailVerification = 0, PasswordReset = 1, SensitiveChange = 2, AdminLogin = 3 }
public enum OrderStatus { Pending = 0, Confirmed = 1, Processing = 2, Dispatched = 3, Delivered = 4, Cancelled = 5 }
public enum PaymentMode { Esewa = 0, CashOnDelivery = 1, Credit = 2 }
public enum PaymentStatus { Unpaid = 0, Partial = 1, Paid = 2 }
public enum PaymentMethod { Esewa = 0, Cash = 1, Bank = 2, Cheque = 3 }
public enum PaymentTxnStatus { Pending = 0, Completed = 1, Failed = 2, Cancelled = 3 }
public enum LedgerEntryType { Debit = 0, Credit = 1 }
public enum DeliveryMode { Pickup = 0, LocalDelivery = 1, BulkTransport = 2 }
public enum FileCategory { Logo = 0, ProductImage = 1, Avatar = 2, PaymentReceipt = 3, Document = 4 }
