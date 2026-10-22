namespace ProFuel.Models
{
    public enum OrderStatus
    {
        Processing = 0,
        Shipped = 1,
        OnTheWay = 2,
        Delivered = 3,
        Cancelled = 4
    }

    public enum PaymentStatus
    {
        Pending = 0,
        Paid = 1,
        Failed = 2,
        Refunded = 3
    }

    public enum PaymentMethod
    {
        Card = 0,
        CashOnDelivery = 1
    }
}