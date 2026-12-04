using System.Globalization;

namespace BlackFriday.Models;

public static class Fechas
{
    public const string Jueves = "2026-11-26";
    public const string Viernes = "2026-11-27";

    /// <summary>Umbral (%) bajo el cual una promoción se considera de margen bajo (igual al ejemplo de /alertas).</summary>
    public const double UmbralMargenBajo = 10;
}

/// <summary>Formatos fijos (cultura invariante) para que dólares y SVG se vean igual en cualquier PC.</summary>
public static class Fmt
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly string[] Dias =
        { "domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado" };

    private static readonly string[] Meses =
        { "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio",
          "agosto", "septiembre", "octubre", "noviembre", "diciembre" };

    public static string Usd(decimal v) =>
        v < 0 ? "-$" + (-v).ToString("N2", Inv) : "$" + v.ToString("N2", Inv);

    public static string Pct(double? v) =>
        v is null ? "N/D" : v.Value.ToString("N2", Inv) + "%";

    public static string PctSigno(double? v) =>
        v is null ? "N/D" : (v.Value >= 0 ? "+" : "") + v.Value.ToString("N2", Inv) + "%";

    public static string Num(int v) => v.ToString("N0", Inv);

    /// <summary>Número con punto decimal fijo (necesario para atributos SVG).</summary>
    public static string F(double v, int decimales = 1) => v.ToString("F" + decimales, Inv);

    /// <summary>Misma regla que la API: si el valor inicial es 0, la variación es nula.</summary>
    public static double? Variacion(decimal a, decimal b) =>
        a == 0 ? null : (double)(100 * (b - a) / a);

    public static string FechaLarga(string iso) =>
        DateOnly.TryParseExact(iso, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d)
            ? $"{Dias[(int)d.DayOfWeek]} {d.Day} de {Meses[d.Month - 1]} de {d.Year}"
            : iso;
}
