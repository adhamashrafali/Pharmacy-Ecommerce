using System;
using System.Collections.Generic;

namespace Pharmacy.DAL.Entities;

public partial class ProductImage
{
    public long Id { get; set; }

    public long ProductId { get; set; }

    public string ObjectKey { get; set; } = null!;



    public virtual Product Product { get; set; } = null!;
}
