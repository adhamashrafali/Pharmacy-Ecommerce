using System;
using System.Collections.Generic;
using System.Text;

namespace Pharmacy.DAL.Enums
{
    public enum OrderStatus
    {
        PendingReview = 0,
        Preparing = 1,
        OutForDelivery = 2,
        Delivered = 3,
        Cancelled = 4,
        Returned = 5
    }

    public enum OrderType
    {
        Normal = 1,
        Prescription = 2,
        Manual = 3
    }

    public enum UnavailablePolicy
    {
        Replace = 1,
        Remove = 2,
        Cancel = 3
    }

    public enum DiscountType
    {
        Percent = 1,
        Fixed = 2
    }

    public enum ProductRequestStatus
    {
        Pending = 1,
        Approved = 2,
        Rejected = 3
    }
}
