using System.Diagnostics;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using BlackFriday.Models;

namespace BlackFriday.Services;

public class ApiException : Exception
{
    public int Estado { get; }

    public ApiException(int estado, string detalle)
        : base(estado == 0 ? detalle : $"HTTP {estado}: {detalle}") => Estado = estado;
}

public record SondeoResultado(int Estado, string Cuerpo, long Ms, string? ErrorConexion)
{
    public JsonElement? Json { get; init; }
}

public class BlackFridayApi(HttpClient http)
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    private static readonly JsonSerializerOptions Bonito = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private const string MensajeSinConexion =
        "No se pudo conectar con la API de Python. ¿Está corriendo uvicorn en http://127.0.0.1:8000?";


    public Task<CalidadDto> CalidadAsync() => GetAsync<CalidadDto>("calidad");

    public Task<ResumenDto> ResumenAsync(FiltrosVentas f) =>
        GetAsync<ResumenDto>("resumen" + Consulta(
            ("fecha", f.Fecha), ("categoria", f.Categoria), ("sucursal", f.Sucursal)));

    public Task<VentasDto> VentasAsync(FiltrosVentas f) =>
        GetAsync<VentasDto>("ventas" + Consulta(
            ("fecha", f.Fecha), ("categoria", f.Categoria), ("sucursal", f.Sucursal),
            ("limite", f.Limite.ToString(CultureInfo.InvariantCulture))));

    public Task<List<ProductoTopDto>> TopAsync(FiltrosVentas f, int? limite = null) =>
        GetAsync<List<ProductoTopDto>>("productos/top" + Consulta(
            ("fecha", f.Fecha), ("categoria", f.Categoria), ("sucursal", f.Sucursal),
            ("limite", (limite ?? f.Limite).ToString(CultureInfo.InvariantCulture))));

    public Task<ComparacionDto> CompararAsync(
        string? fechaA, string? fechaB, string? categoria, string? sucursal) =>
        GetAsync<ComparacionDto>("comparar" + Consulta(
            ("fecha_a", fechaA), ("fecha_b", fechaB),
            ("categoria", categoria), ("sucursal", sucursal)));

    public Task<List<AlertaDto>> AlertasAsync(FiltrosVentas f) =>
        GetAsync<List<AlertaDto>>("alertas" + Consulta(
            ("fecha", f.Fecha), ("categoria", f.Categoria), ("sucursal", f.Sucursal),
            ("margen_minimo", f.MargenMinimo.ToString(CultureInfo.InvariantCulture))));


    public async Task<SondeoResultado> SondearAsync(string ruta)
    {
        ruta = (ruta ?? "").Trim().TrimStart('/');

        if (ruta.Contains("://") || ruta.StartsWith("//"))
            return new SondeoResultado(0, "", 0, "Solo se permiten rutas relativas de la API (por ejemplo: resumen?fecha=2026-11-27).");

        var reloj = Stopwatch.StartNew();
        try
        {
            using var resp = await http.GetAsync(ruta);
            var cuerpo = await resp.Content.ReadAsStringAsync();
            reloj.Stop();

            JsonElement? json = null;
            var texto = cuerpo;
            try
            {
                using var doc = JsonDocument.Parse(cuerpo);
                json = doc.RootElement.Clone();
                texto = JsonSerializer.Serialize(doc.RootElement, Bonito);
            }
            catch (JsonException) { /* la respuesta no era JSON: se muestra tal cual */ }

            return new SondeoResultado((int)resp.StatusCode, texto, reloj.ElapsedMilliseconds, null)
            { Json = json };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
                                      or UriFormatException or InvalidOperationException)
        {
            reloj.Stop();
            return new SondeoResultado(0, "", reloj.ElapsedMilliseconds,
                ex is HttpRequestException ? MensajeSinConexion : "Ruta inválida o la API tardó demasiado.");
        }
    }


    private async Task<T> GetAsync<T>(string rutaYConsulta)
    {
        HttpResponseMessage resp;
        try
        {
            resp = await http.GetAsync(rutaYConsulta);
        }
        catch (HttpRequestException)
        {
            throw new ApiException(0, MensajeSinConexion);
        }
        catch (TaskCanceledException)
        {
            throw new ApiException(0, "La API tardó demasiado en responder.");
        }

        using (resp)
        {
            var cuerpo = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new ApiException((int)resp.StatusCode, ExtraerDetalle(cuerpo));

            try
            {
                return JsonSerializer.Deserialize<T>(cuerpo, Opciones)
                       ?? throw new ApiException(500, "La API devolvió una respuesta vacía.");
            }
            catch (JsonException)
            {
                throw new ApiException(500, "La API devolvió un JSON con un formato inesperado.");
            }
        }
    }

    private static string Consulta(params (string Clave, string? Valor)[] pares)
    {
        var partes = pares
            .Where(p => !string.IsNullOrWhiteSpace(p.Valor))
            .Select(p => $"{p.Clave}={Uri.EscapeDataString(p.Valor!.Trim())}");
        var q = string.Join("&", partes);
        return q.Length == 0 ? "" : "?" + q;
    }

    private static string ExtraerDetalle(string cuerpo)
    {
        try
        {
            using var doc = JsonDocument.Parse(cuerpo);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("detail", out var detalle))
            {
                if (detalle.ValueKind == JsonValueKind.String)
                    return detalle.GetString() ?? cuerpo;

                if (detalle.ValueKind == JsonValueKind.Array)
                {
                    var mensajes = new List<string>();
                    foreach (var e in detalle.EnumerateArray())
                    {
                        var campo = "parámetro";
                        if (e.TryGetProperty("loc", out var loc) &&
                            loc.ValueKind == JsonValueKind.Array && loc.GetArrayLength() > 0)
                            campo = loc[loc.GetArrayLength() - 1].ToString();

                        var msg = e.TryGetProperty("msg", out var m) ? m.GetString() : "valor inválido";
                        mensajes.Add($"{campo}: {msg}");
                    }
                    if (mensajes.Count > 0) return string.Join(" · ", mensajes);
                }
            }
        }
        catch (JsonException) {}

        return string.IsNullOrWhiteSpace(cuerpo) ? "Error sin detalle." : cuerpo;
    }
}
