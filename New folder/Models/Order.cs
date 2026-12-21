
namespace Ghaforv3.Models
{
    using System;
    using System.Collections.Generic;

    public partial class Order
    {
        public Order()
        {
            this.OrderItems = new HashSet<OrderItem>();
            this.Payments = new HashSet<Payment>();
        }
    
        public int Id { get; set; }
        public int UserId { get; set; }
        public int AddressId { get; set; }
        public byte Status { get; set; }
        public decimal TotalAmount { get; set; }
        public System.DateTime CreatedAt { get; set; }
        public Nullable<decimal> RefundedAmount { get; set; }   // جمع مبالغ عودت‌داده‌شده (تومان)
        public Nullable<System.DateTime> RefundedAt { get; set; }
        public string RefundRef { get; set; }                   // آخرین کد پیگیری عودت
        public string RefundNote { get; set; }                  // گزارش عودت‌ها (هر خط یک عودت)
        public string RefundedBy { get; set; }                  // آخرین مدیر ثبت‌کنندهٔ عودت
        public Nullable<byte> ShippingMode { get; set; }        // 0 پیش‌کرایه، 1 پس‌کرایه، 2 رایگان (خالی = سفارش قدیمی)
        public Nullable<decimal> ShippingCost { get; set; }     // هزینهٔ ارسالِ اضافه‌شده به مبلغ سفارش
        public string Carrier { get; set; }                     // روش ارسال انتخابی مشتری (پست، تیپاکس، ...)
        public string ShippingNote { get; set; }                // توضیح مشتری برای ارسال
        public string TrackingCode { get; set; }                // کد رهگیری مرسوله
        public string TrackingCarrier { get; set; }             // حمل‌کنندهٔ واقعی
        public Nullable<System.DateTime> ShippedAt { get; set; }
    
        public virtual Address Address { get; set; }
        public virtual ICollection<OrderItem> OrderItems { get; set; }
        public virtual User User { get; set; }
        public virtual ICollection<Payment> Payments { get; set; }
    }
}
