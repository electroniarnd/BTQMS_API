namespace BTQMS.Domain.Enums;

public enum TransactionStatus { Open, InProgress, Held, Completed, Voided, Returned }
public enum TransactionChannel { InStore, Online }
public enum PaymentMethod     { Cash, Mada, Card, GiftVoucher, StoreCredit, Online }
public enum POStatus           { Draft, Submitted, PartiallyReceived, FullyReceived, Closed, Cancelled }
public enum GRNStatus          { Pending, Confirmed, Cancelled }
public enum UserRole           { Owner, Manager, Cashier, Clerk }
public enum StockAdjReason
{
    ADJ01_DamagedInStore,
    ADJ02_StocktakeVariance,
    ADJ03_SupplierReturn,
    ADJ04_Found,
    ADJ05_GRNErrorReversal,
    ADJ06_CustomerReturnDamaged,
    ADJ07_InternalTransfer
}
