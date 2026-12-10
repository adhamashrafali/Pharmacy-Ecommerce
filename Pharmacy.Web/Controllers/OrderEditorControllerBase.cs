using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;

namespace Pharmacy.Web.Controllers;

// Inherited by the two role-authorized Area controllers; no standalone route.
public abstract class OrderEditorControllerBase(IOrderService orders, IOrderReviewService reviews, IDriverDirectory drivers):Controller
{
    private const string EditorView="~/Views/Shared/OrderEditor.cshtml";
    protected IOrderService Orders => orders;

    protected async Task<List<OrderVm>> ListOrdersAsync(OrderStatus? status, string? search, int page, CancellationToken ct)
    {
        var result = await orders.SearchAsync(User.ToActor(), new OrderFilterDto(Status: status, Page: page, Search: search), ct);
        ViewData["OrderFilter"] = new OrderListFilter(status, search, result.Page, result.PageSize, result.Total);
        if (result.Items.Any(o => o.Status == OrderStatus.Preparing))
            ViewData["OrderDrivers"] = await drivers.ActiveDriversAsync(User, ct);
        return result.Items.Select(OrderViews.Order).ToList();
    }

    protected async Task<IActionResult> ShowOrderAsync(long id, string role, CancellationToken ct)
    {
        OrderVm? order;
        try
        {
            order = OrderViews.Order(await orders.GetAsync(User.ToActor(), id, ct));
            if (order?.Status == OrderStatus.Preparing)
                ViewData["OrderDrivers"] = await drivers.ActiveDriversAsync(User, ct);
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        if (order is null) return NotFound();
        ViewData["StaffRole"] = role;
        ViewData["DriverDelivery"] = false;
        return View("~/Views/Account/Order.cshtml", order);
    }

    [HttpGet]
    public async Task<IActionResult> Review(long id, CancellationToken cancellationToken)
    {
        try
        {
            var editor = await reviews.GetAsync(User.ToActor(), id, cancellationToken);
            var model = new OrderReviewVm
            {
                Id = id, ZoneId = editor.Order.Shipping.ZoneId,
                RequestReviewNotes = editor.Order.Requests.FirstOrDefault()?.ReviewNotes,
                Lines = editor.Order.Items.Select(i => new ReviewLineVm
                {
                    OriginalProductId = i.ProductId, ProductId = i.ProductId, Quantity = i.Quantity,
                    ReplacementReason = i.ReplacementReason
                }).ToList()
            };
            PopulateEditor(model, editor);
            return View(EditorView, model);
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.InvalidState)
        {
            return RedirectToAction("Order", new { id });
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    [HttpPost]
    public async Task<IActionResult> Review(OrderReviewVm model, string command, CancellationToken cancellationToken)
    {
        if (command is not ("quote" or "calculate" or "save" or "approve")) return BadRequest();

        var actor = User.ToActor();
        ReviewQuoteDto? quote = null;
        try
        {
            if (ModelState.IsValid)
            {
                var input = new ReviewOrderDto(model.ZoneId, model.RemoveCoupon, model.CustomerConsentConfirmed,
                    model.RequestReviewNotes, model.Lines.Select(l =>
                        new ReviewItemInputDto(l.OriginalProductId, l.ProductId, l.Quantity, l.ReplacementReason)).ToList());
                if (command is "approve" or "save")
                {
                    var saved = command == "approve"
                        ? await reviews.ApproveAsync(actor, model.Id, input, cancellationToken)
                        : await reviews.SaveAsync(actor, model.Id, input, cancellationToken);
                    TempData["Message"] = "Order updated / تم تحديث الطلب";
                    return RedirectToAction(saved.Status == OrderStatus.PendingReview ? nameof(Review) : "Order", new { id = saved.Id });
                }
                quote = await reviews.QuoteAsync(actor, model.Id, input, cancellationToken);
                foreach (var error in quote.Errors) ModelState.AddModelError("", error);
            }
        }
        catch (BusinessException ex) when (ex.Error is BusinessError.Validation or BusinessError.RuleViolation)
        {
            ModelState.AddModelError(ex.Field ?? "", ex.Message);
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }

        if (command == "quote")
            return Json(new
            {
                errors = ModelState.Values.SelectMany(v => v.Errors)
                    .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid input" : e.ErrorMessage),
                subtotal = quote?.Subtotal, discount = quote?.CouponDiscount, delivery = quote?.DeliveryFee,
                total = quote?.Total, cancelRequired = quote?.CancelRequired ?? false,
                lines = quote?.Lines.Select(l => new { productId = l.Product.Id, quantity = l.Quantity, total = l.LineTotal })
            });

        try { PopulateEditor(model, await reviews.GetAsync(actor, model.Id, cancellationToken)); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        if (quote is not null)
            model.Calculation = new ReviewCalculationVm
            {
                Lines = quote.Lines.Select(l => new CartLineVm(OrderViews.Product(l.Product), l.Quantity)
                    { ReplacementReason = l.ReplacementReason }).ToList(),
                DeliveryFee = quote.DeliveryFee, CouponDiscount = quote.CouponDiscount, CancelRequired = quote.CancelRequired,
                Errors = quote.Errors.ToList()
            };
        return View(EditorView, model);
    }

    [HttpPost]
    public async Task<IActionResult> Reject(CancelOrderVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest();
        try { await reviews.RejectAsync(User.ToActor(), model.Id, model.Reason, cancellationToken); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        TempData["Message"] = "Order rejected / تم رفض الطلب";
        return RedirectToAction("Order", new { id = model.Id });
    }

    private void PopulateEditor(OrderReviewVm model, OrderEditorDto editor)
    {
        model.Order = OrderViews.Order(editor.Order);
        model.Catalog = editor.Catalog.Select(OrderViews.Product).ToList();
        model.Zones = editor.Zones.Select(OrderViews.Zone).ToList();
        if (editor.ReferenceData is { } references)
        {
            ViewData["ReviewCategories"] = references.Categories.Select(c => new CategoryVm
                { Id = c.Id, NameAr = c.NameAr, NameEn = c.NameEn }).ToList();
            ViewData["ReviewBrands"] = references.Brands.Select(b => new BrandVm { Id = b.Id, Name = b.Name }).ToList();
            var brands = references.Brands.ToDictionary(b => b.Id, b => b.Name);
            foreach (var product in model.Catalog)
                if (product.BrandId is int id && brands.TryGetValue(id, out var name))
                    product.BrandName = name;
        }
    }

}
