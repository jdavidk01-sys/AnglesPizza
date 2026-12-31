using AngelesPizza.Enums;
using System.ComponentModel.DataAnnotations;

namespace AngelesPizza.ViewModels
{
    public class SelfOrderRequest
    {
        [Required(ErrorMessage = "Selecciona el tipo de pedido.")]
        public OrderType OrderType { get; set; }

        public int? TableId { get; set; }

        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(150)]
        public string CustomerName { get; set; } = string.Empty;

        [Required(ErrorMessage = "El teléfono es obligatorio.")]
        [StringLength(10, MinimumLength = 10, ErrorMessage = "El teléfono debe tener exactamente 10 dígitos.")]
        [RegularExpression(@"^\d{10}$", ErrorMessage = "El teléfono debe contener únicamente 10 dígitos.")]
        public string CustomerPhone { get; set; } = string.Empty;

        [StringLength(250)]
        public string? Address { get; set; }

        [StringLength(250)]
        public string? Reference { get; set; }
    }
}
