using AngelesPizza.Data;
using AngelesPizza.Enums;
using AngelesPizza.Extensions;
using AngelesPizza.Models;
using AngelesPizza.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AngelesPizza.Controllers
{
    [AllowAnonymous]
    public class SelfOrderController : Controller
    {
        private const string CartSessionKey = "CLIENT_CART";
        private readonly ApplicationDbContext _context;

        public SelfOrderController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? tableId = null)
        {
            var registerOpen = await HasOpenRegister();
            ViewBag.RegisterOpen = registerOpen;
            ViewBag.TableId = (int?)null;
            ViewBag.TableName = null;
            ViewBag.InvalidTableId = false;
            ViewBag.IsTableOrder = false;

            var tables = await _context.RestaurantTables
                .Where(t => t.IsActive)
                .OrderBy(t => t.Name)
                .ToListAsync();

            if (tableId.HasValue)
            {
                var selectedTable = tables.FirstOrDefault(t => t.Id == tableId.Value);
                ViewBag.TableId = selectedTable?.Id;
                ViewBag.TableName = selectedTable?.Name;
                ViewBag.InvalidTableId = selectedTable == null;
                ViewBag.IsTableOrder = selectedTable != null;
            }

            ViewBag.Tables = tables;
            var categories = registerOpen
                ? await _context.Categories
                    .Where(c => c.IsActive && c.Products.Any(p => p.IsAvailable))
                    .OrderBy(c => c.Name)
                    .ToListAsync()
                : new List<Category>();

            return View(categories);
        }

        [HttpGet]
        public async Task<IActionResult> GetProducts(int categoryId)
        {
            if (!await HasOpenRegister())
                return RegisterClosedResponse();

            var categoryIsActive = await _context.Categories
                .AnyAsync(c => c.Id == categoryId && c.IsActive);
            if (!categoryIsActive)
                return NotFound();

            var products = await _context.Products
                .Where(p => p.IsAvailable && p.CategoryId == categoryId)
                .OrderBy(p => p.Name)
                .Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.Description,
                    p.Price,
                    HasImage = p.ImageData != null
                })
                .ToListAsync();

            return Json(products);
        }

        [HttpGet]
        public async Task<IActionResult> GetCategoryImage(int id)
        {
            var category = await _context.Categories
                .Where(c => c.Id == id && c.IsActive)
                .Select(c => c.ImageData)
                .FirstOrDefaultAsync();

            return category == null
                ? File("~/images/no-image.png", "image/png")
                : File(category, "image/jpeg");
        }

        [HttpGet]
        public async Task<IActionResult> GetProductImage(int id)
        {
            var image = await _context.Products
                .Where(p => p.Id == id && p.IsAvailable)
                .Select(p => p.ImageData)
                .FirstOrDefaultAsync();

            return image == null
                ? File("~/images/no-image.png", "image/png")
                : File(image, "image/jpeg");
        }

        [HttpGet]
        public async Task<IActionResult> GetProductModifiers(int productId)
        {
            if (!await HasOpenRegister())
                return RegisterClosedResponse();

            var productIsAvailable = await _context.Products
                .AnyAsync(p => p.Id == productId && p.IsAvailable && p.Category.IsActive);
            if (!productIsAvailable)
                return NotFound();

            var modifiers = await _context.ProductModifierProducts
                .Where(link => link.ProductId == productId && link.ProductModifier.IsActive)
                .OrderBy(link => link.ProductModifier.Name)
                .Select(link => new
                {
                    id = link.ProductModifier.Id,
                    name = link.ProductModifier.Name,
                    extraCost = link.ProductModifier.ExtraCost
                })
                .ToListAsync();

            return Json(modifiers);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddToCart(int productId, int quantity, string? notes, List<int>? modifierIds)
        {
            if (!await HasOpenRegister())
                return RegisterClosedResponse();

            if (quantity < 1 || quantity > 100)
                return BadRequest(new { message = "La cantidad debe estar entre 1 y 100." });

            if (notes?.Length > 500)
                return BadRequest(new { message = "Las observaciones no pueden superar 500 caracteres." });

            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.Id == productId && p.IsAvailable && p.Category.IsActive);
            if (product == null)
                return BadRequest(new { message = "El producto ya no está disponible." });

            var selectedModifierIds = (modifierIds ?? new List<int>()).Distinct().ToList();
            var modifiers = await _context.ProductModifierProducts
                .Where(link => link.ProductId == product.Id &&
                               selectedModifierIds.Contains(link.ProductModifierId) &&
                               link.ProductModifier.IsActive)
                .Select(link => link.ProductModifier)
                .ToListAsync();

            if (modifiers.Count != selectedModifierIds.Count)
                return BadRequest(new { message = "Uno o más adicionales ya no están disponibles para este producto." });

            var cart = ReadCart();
            cart.Add(new TempOrderItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Price = product.Price,
                Quantity = quantity,
                Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
                ModifierIds = modifiers.Select(m => m.Id).ToList(),
                ModifierNames = modifiers.Select(m => m.Name).ToList(),
                ExtraCost = modifiers.Sum(m => m.ExtraCost)
            });
            HttpContext.Session.SetObject(CartSessionKey, cart);

            return Json(new { ok = true, count = cart.Sum(item => item.Quantity) });
        }

        [HttpGet]
        public async Task<IActionResult> GetCart()
        {
            if (!await HasOpenRegister())
                return RegisterClosedResponse();

            return Json(ReadCart());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveFromCart(int index)
        {
            if (!await HasOpenRegister())
                return RegisterClosedResponse();

            var cart = ReadCart();
            if (index < 0 || index >= cart.Count)
                return BadRequest(new { message = "El producto ya no está en el carrito." });

            cart.RemoveAt(index);
            HttpContext.Session.SetObject(CartSessionKey, cart);
            return Json(new { ok = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirm(SelfOrderRequest request)
        {
            if (!await HasOpenRegister())
                return Json(new { ok = false, message = ClosedRegisterMessage });

            if (!ModelState.IsValid)
            {
                var validationMessage = ModelState.Values
                    .SelectMany(value => value.Errors)
                    .Select(error => error.ErrorMessage)
                    .FirstOrDefault();
                return Json(new { ok = false, message = validationMessage ?? "Revisa los datos del pedido." });
            }

            if (!Enum.IsDefined(request.OrderType))
                return Json(new { ok = false, message = "Selecciona un tipo de pedido válido." });

            if (request.OrderType == OrderType.Domicilio && string.IsNullOrWhiteSpace(request.Address))
                return Json(new { ok = false, message = "La dirección es obligatoria para pedidos a domicilio." });

            if (request.OrderType == OrderType.Mesa && !request.TableId.HasValue)
                return Json(new { ok = false, message = "Selecciona una mesa para el pedido." });

            if (request.OrderType == OrderType.Mesa && !await _context.RestaurantTables
                    .AnyAsync(t => t.Id == request.TableId && t.IsActive))
                return Json(new { ok = false, message = "La mesa seleccionada no está disponible." });

            var cart = ReadCart();
            if (cart.Count == 0)
                return Json(new { ok = false, message = "Agrega al menos un producto al pedido." });

            var customer = await _context.Customers
                .FirstOrDefaultAsync(c => c.Phone == request.CustomerPhone);
            if (customer == null)
            {
                customer = new Customer
                {
                    Name = request.CustomerName.Trim(),
                    Phone = request.CustomerPhone.Trim(),
                    Address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim(),
                    Reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim()
                };
            }
            else
            {
                customer.Name = request.CustomerName.Trim();
                if (!string.IsNullOrWhiteSpace(request.Address))
                    customer.Address = request.Address.Trim();
                if (!string.IsNullOrWhiteSpace(request.Reference))
                    customer.Reference = request.Reference.Trim();
            }

            var order = new Order
            {
                OrderNumber = await _context.Orders.CountAsync() + 1,
                CreatedAt = DateTime.UtcNow,
                OrderType = request.OrderType,
                Origin = "Autopedido",
                Status = OrderStatus.Creado,
                Customer = customer,
                RestaurantTableId = request.OrderType == OrderType.Mesa ? request.TableId : null,
                DeliveryCost = 0
            };

            var subtotal = 0;
            foreach (var cartItem in cart)
            {
                if (cartItem.Quantity < 1 || cartItem.Quantity > 100)
                    return Json(new { ok = false, message = "La cantidad de un producto del carrito no es válida." });

                var product = await _context.Products
                    .FirstOrDefaultAsync(p => p.Id == cartItem.ProductId && p.IsAvailable && p.Category.IsActive);
                if (product == null)
                    return Json(new { ok = false, message = "Un producto del pedido ya no está disponible. Actualiza el carrito e inténtalo nuevamente." });

                var modifierIds = cartItem.ModifierIds.Distinct().ToList();
                var modifiers = modifierIds.Count == 0
                    ? new List<ProductModifier>()
                    : await _context.ProductModifierProducts
                        .Where(link => link.ProductId == product.Id &&
                                       modifierIds.Contains(link.ProductModifierId) &&
                                       link.ProductModifier.IsActive)
                        .Select(link => link.ProductModifier)
                        .ToListAsync();

                if (modifiers.Count != modifierIds.Count)
                    return Json(new { ok = false, message = "Un adicional del pedido ya no está disponible. Actualiza el carrito e inténtalo nuevamente." });

                var detail = new OrderDetail
                {
                    ProductId = product.Id,
                    Price = product.Price,
                    Quantity = cartItem.Quantity,
                    Status = OrderStatus.Fila,
                    Notes = cartItem.Notes,
                    OrderDetailModifiers = modifiers.Select(modifier => new OrderDetailModifier
                    {
                        ProductModifierId = modifier.Id,
                        ExtraCost = modifier.ExtraCost
                    }).ToList()
                };
                order.OrderDetails.Add(detail);
                subtotal += (product.Price + modifiers.Sum(modifier => modifier.ExtraCost)) * cartItem.Quantity;
            }

            order.SubTotal = subtotal;
            order.Tax = 0;
            order.Total = order.SubTotal + order.Tax + order.DeliveryCost;

            _context.Orders.Add(order);
            await _context.SaveChangesAsync();
            HttpContext.Session.Remove(CartSessionKey);

            return Json(new { ok = true, orderNumber = order.OrderNumber });
        }

        private List<TempOrderItem> ReadCart()
        {
            return HttpContext.Session.GetObject<List<TempOrderItem>>(CartSessionKey) ?? new List<TempOrderItem>();
        }

        private Task<bool> HasOpenRegister()
        {
            return _context.CashRegisters.AnyAsync(register => register.IsClosed == false || register.IsClosed == null);
        }

        private const string ClosedRegisterMessage = "Por el momento no estamos recibiendo pedidos en línea. Inténtalo nuevamente más tarde.";

        private IActionResult RegisterClosedResponse()
        {
            return StatusCode(StatusCodes.Status409Conflict, new { message = ClosedRegisterMessage });
        }
    }
}
