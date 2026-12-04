using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace BlackFriday.Models;

/// <summary>Producto del catálogo (se guarda en App_Data/catalogo.json). Es inmutable: se modifica con "with".</summary>
public record ProductoCatalogo
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Nombre { get; init; } = "";
    public string Categoria { get; init; } = "";
    public string Descripcion { get; init; } = "";
    public decimal PrecioNormal { get; init; }
    public decimal Costo { get; init; }
    public decimal PrecioPromo { get; init; }
    public bool PromoActiva { get; init; } = true;

    /// <summary>Nombre del archivo en App_Data/uploads (null = sin imagen).</summary>
    public string? Imagen { get; init; }
    public DateTime Creado { get; init; } = DateTime.UtcNow;

    [JsonIgnore] public decimal PrecioActual => PromoActiva ? PrecioPromo : PrecioNormal;

    [JsonIgnore]
    public double DescuentoPct =>
        PromoActiva && PrecioNormal > 0 ? (double)(100 * (PrecioNormal - PrecioPromo) / PrecioNormal) : 0;

    /// <summary>Margen % sobre el precio vigente (misma fórmula de /alertas).</summary>
    [JsonIgnore]
    public double MargenPct =>
        PrecioActual > 0 ? (double)(100 * (PrecioActual - Costo) / PrecioActual) : 0;
}

/// <summary>Datos que el usuario captura para crear un producto.</summary>
public record DatosProducto(
    string Nombre, string Categoria, string Descripcion,
    decimal PrecioNormal, decimal Costo, decimal PrecioPromo, bool PromoActiva);

/// <summary>Modelo del formulario "Agregar producto" (validación con DataAnnotations).</summary>
public class NuevoProductoModel : IValidatableObject
{
    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [StringLength(60, ErrorMessage = "El nombre admite máximo 60 caracteres.")]
    public string Nombre { get; set; } = "";

    [Required(ErrorMessage = "La categoría es obligatoria.")]
    [StringLength(40, ErrorMessage = "La categoría admite máximo 40 caracteres.")]
    public string Categoria { get; set; } = "";

    [StringLength(200, ErrorMessage = "La descripción admite máximo 200 caracteres.")]
    public string? Descripcion { get; set; }

    [Range(0.01, 1_000_000, ErrorMessage = "El precio normal debe estar entre 0.01 y 1,000,000.")]
    public decimal PrecioNormal { get; set; }

    [Range(0, 1_000_000, ErrorMessage = "El costo debe estar entre 0 y 1,000,000.")]
    public decimal Costo { get; set; }

    [Range(0.01, 1_000_000, ErrorMessage = "El precio promocional debe estar entre 0.01 y 1,000,000.")]
    public decimal PrecioPromo { get; set; }

    public bool PromoActiva { get; set; } = true;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (PrecioPromo > PrecioNormal)
            yield return new ValidationResult(
                "El precio promocional no puede superar el precio normal.",
                new[] { nameof(PrecioPromo) });
    }

    public DatosProducto ADatos() =>
        new(Nombre, Categoria, Descripcion ?? "", PrecioNormal, Costo, PrecioPromo, PromoActiva);
}
