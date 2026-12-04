using System.Text.Json;
using BlackFriday.Models;

namespace BlackFriday.Services;

public class CatalogoException(string mensaje) : Exception(mensaje);

public class CatalogoService
{
    public const int MaxImagenBytes = 3 * 1024 * 1024;   // 3 MB

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private readonly SemaphoreSlim _candado = new(1, 1);
    private readonly string _archivo;
    private List<ProductoCatalogo>? _cache;

    public string UploadsPath { get; }

    public CatalogoService(IWebHostEnvironment env)
    {
        var datos = Path.Combine(env.ContentRootPath, "App_Data");
        UploadsPath = Path.Combine(datos, "uploads");
        Directory.CreateDirectory(UploadsPath);
        _archivo = Path.Combine(datos, "catalogo.json");
    }


    public async Task<IReadOnlyList<ProductoCatalogo>> ListarAsync()
    {
        await _candado.WaitAsync();
        try
        {
            var lista = await CargarAsync();
            return lista.OrderBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        finally { _candado.Release(); }
    }


    public async Task<ProductoCatalogo> AgregarAsync(DatosProducto datos, byte[]? imagen)
    {
        var d = Normalizar(datos);
        Validar(d);

        await _candado.WaitAsync();
        string? archivoImagen = null;
        try
        {
            var lista = await CargarAsync();

            if (lista.Any(p => string.Equals(p.Nombre, d.Nombre, StringComparison.OrdinalIgnoreCase)))
                throw new CatalogoException($"Ya existe un producto llamado «{d.Nombre}».");

            if (imagen is { Length: > 0 })
                archivoImagen = await GuardarImagenAsync(imagen);

            var nuevo = new ProductoCatalogo
            {
                Nombre = d.Nombre,
                Categoria = d.Categoria,
                Descripcion = d.Descripcion,
                PrecioNormal = d.PrecioNormal,
                Costo = d.Costo,
                PrecioPromo = d.PrecioPromo,
                PromoActiva = d.PromoActiva,
                Imagen = archivoImagen
            };

            lista.Add(nuevo);
            try { await PersistirAsync(lista); }
            catch
            {
                lista.Remove(nuevo);          // no dejar en memoria algo que no quedó en disco
                BorrarImagen(archivoImagen);
                throw;
            }
            return nuevo;
        }
        finally { _candado.Release(); }
    }


    public async Task<ProductoCatalogo> ActualizarPromocionAsync(Guid id, decimal precioPromo, bool activa)
    {
        precioPromo = Math.Round(precioPromo, 2, MidpointRounding.AwayFromZero);

        await _candado.WaitAsync();
        try
        {
            var lista = await CargarAsync();
            var i = lista.FindIndex(p => p.Id == id);
            if (i < 0) throw new CatalogoException("El producto ya no existe.");

            var actual = lista[i];
            if (precioPromo <= 0 || precioPromo > actual.PrecioNormal)
                throw new CatalogoException(
                    $"El precio promocional debe ser mayor que 0 y no superar el precio normal ({Fmt.Usd(actual.PrecioNormal)}).");

            var nuevo = actual with { PrecioPromo = precioPromo, PromoActiva = activa };
            lista[i] = nuevo;
            try { await PersistirAsync(lista); }
            catch { lista[i] = actual; throw; }
            return nuevo;
        }
        finally { _candado.Release(); }
    }


    public async Task<ProductoCatalogo> CambiarImagenAsync(Guid id, byte[] imagen)
    {
        await _candado.WaitAsync();
        string? archivoNuevo = null;
        try
        {
            var lista = await CargarAsync();
            var i = lista.FindIndex(p => p.Id == id);
            if (i < 0) throw new CatalogoException("El producto ya no existe.");

            var actual = lista[i];
            archivoNuevo = await GuardarImagenAsync(imagen);
            var nuevo = actual with { Imagen = archivoNuevo };
            lista[i] = nuevo;
            try { await PersistirAsync(lista); }
            catch { lista[i] = actual; BorrarImagen(archivoNuevo); throw; }

            BorrarImagen(actual.Imagen);       // la anterior ya no se usa
            return nuevo;
        }
        finally { _candado.Release(); }
    }


    public async Task EliminarAsync(Guid id)
    {
        await _candado.WaitAsync();
        try
        {
            var lista = await CargarAsync();
            var i = lista.FindIndex(p => p.Id == id);
            if (i < 0) return;

            var actual = lista[i];
            lista.RemoveAt(i);
            try { await PersistirAsync(lista); }
            catch { lista.Insert(i, actual); throw; }

            BorrarImagen(actual.Imagen);
        }
        finally { _candado.Release(); }
    }


    /// <summary>Devuelve la extensión según los primeros bytes del archivo (no confía en el nombre ni en el Content-Type).</summary>
    public static string? ExtensionPorFirma(byte[] b)
    {
        ReadOnlySpan<byte> datos = b;
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        if (datos.Length >= 3 && datos[0] == 0xFF && datos[1] == 0xD8 && datos[2] == 0xFF) return ".jpg";
        if (datos.StartsWith(png)) return ".png";
        if (datos.StartsWith("GIF87a"u8) || datos.StartsWith("GIF89a"u8)) return ".gif";
        if (datos.Length >= 12 && datos[..4].SequenceEqual("RIFF"u8) && datos.Slice(8, 4).SequenceEqual("WEBP"u8))
            return ".webp";
        return null;
    }

    private async Task<string> GuardarImagenAsync(byte[] datos)
    {
        if (datos.Length > MaxImagenBytes)
            throw new CatalogoException("La imagen supera el máximo de 3 MB.");

        var ext = ExtensionPorFirma(datos)
                  ?? throw new CatalogoException("Formato de imagen no permitido. Usa JPG, PNG, WEBP o GIF.");

        var nombre = $"{Guid.NewGuid():N}{ext}";      // el nombre original del usuario nunca se usa
        await File.WriteAllBytesAsync(Path.Combine(UploadsPath, nombre), datos);
        return nombre;
    }

    private void BorrarImagen(string? nombre)
    {
        if (string.IsNullOrEmpty(nombre)) return;
        try
        {
            var ruta = Path.Combine(UploadsPath, Path.GetFileName(nombre));
            if (File.Exists(ruta)) File.Delete(ruta);
        }
        catch (IOException) { /* si no se puede borrar, queda huérfana pero no rompe nada */ }
        catch (UnauthorizedAccessException) { }
    }


    private async Task<List<ProductoCatalogo>> CargarAsync()
    {
        if (_cache is not null) return _cache;

        if (File.Exists(_archivo))
        {
            try
            {
                var json = await File.ReadAllTextAsync(_archivo);
                _cache = JsonSerializer.Deserialize<List<ProductoCatalogo>>(json, JsonOpts) ?? new();
                return _cache;
            }
            catch (JsonException)
            {
                File.Move(_archivo, _archivo + $".corrupto-{DateTime.Now:yyyyMMddHHmmss}", overwrite: true);
            }
        }

        _cache = DatosIniciales();
        await PersistirAsync(_cache);
        return _cache;
    }

    private async Task PersistirAsync(List<ProductoCatalogo> lista)
    {
        var temporal = _archivo + ".tmp";
        await File.WriteAllTextAsync(temporal, JsonSerializer.Serialize(lista, JsonOpts));
        File.Move(temporal, _archivo, overwrite: true);
    }

    private static List<ProductoCatalogo> DatosIniciales() =>
    [
        new() { Nombre = "Teclado", Categoria = "Accesorios", Descripcion = "Teclado de oficina para tu escritorio.",
                PrecioNormal = 40m, Costo = 20m, PrecioPromo = 30m, PromoActiva = true },
        new() { Nombre = "Mouse", Categoria = "Accesorios", Descripcion = "Mouse óptico de uso diario.",
                PrecioNormal = 20m, Costo = 12m, PrecioPromo = 15m, PromoActiva = true },
        new() { Nombre = "Monitor", Categoria = "Pantallas", Descripcion = "Monitor para trabajo y estudio.",
                PrecioNormal = 180m, Costo = 140m, PrecioPromo = 150m, PromoActiva = true },
    ];


    private static DatosProducto Normalizar(DatosProducto d) => d with
    {
        Nombre = (d.Nombre ?? "").Trim(),
        Categoria = (d.Categoria ?? "").Trim(),
        Descripcion = (d.Descripcion ?? "").Trim(),
        PrecioNormal = Math.Round(d.PrecioNormal, 2, MidpointRounding.AwayFromZero),
        Costo = Math.Round(d.Costo, 2, MidpointRounding.AwayFromZero),
        PrecioPromo = Math.Round(d.PrecioPromo, 2, MidpointRounding.AwayFromZero)
    };

    private static void Validar(DatosProducto d)
    {
        if (d.Nombre.Length == 0) throw new CatalogoException("El nombre es obligatorio.");
        if (d.Nombre.Length > 60) throw new CatalogoException("El nombre admite máximo 60 caracteres.");
        if (d.Categoria.Length == 0) throw new CatalogoException("La categoría es obligatoria.");
        if (d.Categoria.Length > 40) throw new CatalogoException("La categoría admite máximo 40 caracteres.");
        if (d.Descripcion.Length > 200) throw new CatalogoException("La descripción admite máximo 200 caracteres.");
        if (d.PrecioNormal <= 0 || d.PrecioNormal > 1_000_000m)
            throw new CatalogoException("El precio normal debe estar entre 0.01 y 1,000,000.");
        if (d.Costo < 0 || d.Costo > 1_000_000m)
            throw new CatalogoException("El costo debe estar entre 0 y 1,000,000.");
        if (d.PrecioPromo <= 0 || d.PrecioPromo > d.PrecioNormal)
            throw new CatalogoException("El precio promocional debe ser mayor que 0 y no superar el precio normal.");
    }
}
