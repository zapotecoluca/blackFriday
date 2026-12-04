using System.Text.Json.Serialization;

namespace BlackFriday.Models;

// ───────────── DTOs: reflejan el JSON que devuelve la API de FastAPI ─────────────

public class CalidadDto
{
    [JsonPropertyName("originales")] public int Originales { get; set; }
    [JsonPropertyName("duplicados")] public int Duplicados { get; set; }
    [JsonPropertyName("descartadas")] public int Descartadas { get; set; }
    [JsonPropertyName("validas")] public int Validas { get; set; }
}

public class ResumenDto
{
    [JsonPropertyName("registros")] public int Registros { get; set; }
    [JsonPropertyName("unidades")] public int Unidades { get; set; }
    [JsonPropertyName("ingresos")] public decimal Ingresos { get; set; }
    [JsonPropertyName("margen_bruto")] public decimal MargenBruto { get; set; }
    [JsonPropertyName("moneda")] public string Moneda { get; set; } = "USD";

    /// <summary>Margen bruto sobre ingresos, en %. Nulo si no hay ingresos.</summary>
    [JsonIgnore]
    public double? MargenPct => Ingresos == 0 ? null : (double)(100 * MargenBruto / Ingresos);
}

public class VentaDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("fecha")] public string Fecha { get; set; } = "";
    [JsonPropertyName("producto")] public string Producto { get; set; } = "";
    [JsonPropertyName("categoria")] public string Categoria { get; set; } = "";
    [JsonPropertyName("sucursal")] public string Sucursal { get; set; } = "";
    [JsonPropertyName("cantidad")] public int Cantidad { get; set; }
    [JsonPropertyName("precio_normal")] public decimal PrecioNormal { get; set; }
    [JsonPropertyName("precio_venta")] public decimal PrecioVenta { get; set; }
    [JsonPropertyName("costo_unitario")] public decimal CostoUnitario { get; set; }
    [JsonPropertyName("ingreso")] public decimal Ingreso { get; set; }
    [JsonPropertyName("margen_bruto")] public decimal MargenBruto { get; set; }
}

public class VentasDto
{
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("mostrando")] public int Mostrando { get; set; }
    [JsonPropertyName("registros")] public List<VentaDto> Registros { get; set; } = new();
}

public class ProductoTopDto
{
    [JsonPropertyName("producto")] public string Producto { get; set; } = "";
    [JsonPropertyName("unidades")] public int Unidades { get; set; }
    [JsonPropertyName("ingresos")] public decimal Ingresos { get; set; }
    [JsonPropertyName("margen_bruto")] public decimal MargenBruto { get; set; }

    [JsonIgnore]
    public double? MargenPct => Ingresos == 0 ? null : (double)(100 * MargenBruto / Ingresos);
}

public class ComparacionValor
{
    [JsonPropertyName("a")] public decimal A { get; set; }
    [JsonPropertyName("b")] public decimal B { get; set; }
    [JsonPropertyName("diferencia")] public decimal Diferencia { get; set; }

    /// <summary>La API devuelve null cuando el valor inicial es cero.</summary>
    [JsonPropertyName("variacion_pct")] public double? VariacionPct { get; set; }
}

public class ComparacionDto
{
    [JsonPropertyName("fecha_a")] public string FechaA { get; set; } = "";
    [JsonPropertyName("fecha_b")] public string FechaB { get; set; } = "";
    [JsonPropertyName("ingresos")] public ComparacionValor Ingresos { get; set; } = new();
    [JsonPropertyName("margen_bruto")] public ComparacionValor MargenBruto { get; set; } = new();
}

public class AlertaDto
{
    [JsonPropertyName("producto")] public string Producto { get; set; } = "";
    [JsonPropertyName("sucursal")] public string Sucursal { get; set; } = "";
    [JsonPropertyName("margen_pct")] public double MargenPct { get; set; }
}

/// <summary>Filtros compartidos por las pantallas (fecha, categoría, sucursal...).</summary>
public class FiltrosVentas
{
    public string? Fecha { get; set; }
    public string? Categoria { get; set; }
    public string? Sucursal { get; set; }
    public int Limite { get; set; } = 10;
    public decimal MargenMinimo { get; set; } = 10;
}
