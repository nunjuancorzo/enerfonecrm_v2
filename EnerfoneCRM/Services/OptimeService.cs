using System.ComponentModel.DataAnnotations;
using EnerfoneCRM.Models;
using Microsoft.EntityFrameworkCore;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace EnerfoneCRM.Services;

public class OptimeService
{
    public const long MaxTamanoArchivo = 10 * 1024 * 1024;
    public const string ExtensionesPermitidas = ".pdf,.jpg,.jpeg,.png";
    internal const string ErrorFirmaObligatoria = "Añade tu firma para poder enviar la ficha.";

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png"
    };

    private readonly DbContextProvider _dbContextProvider;

    public OptimeService(DbContextProvider dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public static string? ObtenerContentType(string nombreArchivo) =>
        ContentTypes.TryGetValue(Path.GetExtension(nombreArchivo), out var ct) ? ct : null;

    public async Task<bool> ObtenerFormularioHabilitadoAsync(int empresaId)
    {
        await using var context = _dbContextProvider.CreateAuthenticationDbContext();
        var empresa = await context.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == empresaId);
        return empresa?.FormularioOptimeHabilitado ?? false;
    }

    public async Task<List<OptimeSolicitud>> ObtenerTodasAsync()
    {
        await using var context = _dbContextProvider.CreateDbContext();
        return await context.OptimeSolicitudes
            .AsNoTracking()
            .Where(s => s.EmpresaId == context.EmpresaId)
            .OrderByDescending(s => s.FechaCreacion)
            .ToListAsync();
    }

    public async Task<List<OptimeDocumento>> ObtenerDocumentosSinContenidoAsync(int solicitudId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        return await context.OptimeDocumentos
            .AsNoTracking()
            .Where(d => d.SolicitudId == solicitudId)
            .Select(d => new OptimeDocumento
            {
                Id = d.Id,
                SolicitudId = d.SolicitudId,
                Tipo = d.Tipo,
                NombreArchivo = d.NombreArchivo,
                ContentType = d.ContentType,
                FechaCreacion = d.FechaCreacion
            })
            .ToListAsync();
    }

    public async Task<OptimeDocumento?> ObtenerDocumentoAsync(int id)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        return await context.OptimeDocumentos.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
    }

    public async Task CrearAltaFirmadaAsync(OptimeSolicitud solicitud, IEnumerable<OptimeDocumento> documentos)
    {
        var lista = documentos.ToList();
        var firmas = lista.Where(documento => documento.Tipo == OptimeDocumento.TipoFirma).ToList();
        if (firmas.Count != 1)
            throw new ValidationException(ErrorFirmaObligatoria);
        ValidarFirma(firmas[0]);
        await CrearAsync(solicitud, lista);
    }

    internal static void ValidarFirma(OptimeDocumento documento)
    {
        if (documento.ContentType != "image/png" || documento.Contenido is not { Length: > 0 and <= 2 * 1024 * 1024 })
            throw new ValidationException(ErrorFirmaObligatoria);

        try
        {
            var info = Image.Identify(documento.Contenido, out var formato);
            if (info == null || formato.Name != "PNG" || info.Width > 2048 || info.Height > 2048)
                throw new ValidationException(ErrorFirmaObligatoria);
            using var imagen = Image.Load<Rgba32>(documento.Contenido);
            for (var y = 0; y < imagen.Height; y++)
            {
                for (var x = 0; x < imagen.Width; x++)
                {
                    var pixel = imagen[x, y];
                    if (pixel.A > 0 && (pixel.R < 255 || pixel.G < 255 || pixel.B < 255))
                        return;
                }
            }
        }
        catch (ImageFormatException excepcion)
        {
            throw new ValidationException(ErrorFirmaObligatoria, excepcion);
        }
        throw new ValidationException(ErrorFirmaObligatoria);
    }

    public async Task CrearAsync(OptimeSolicitud solicitud, IEnumerable<OptimeDocumento> documentos)
    {
        Normalizar(solicitud);
        
        // Validar que la empresa exista
        if (solicitud.EmpresaId <= 0)
            throw new System.ComponentModel.DataAnnotations.ValidationException("La empresa no es válida");
        
        // Validar que el formulario esté habilitado para esta empresa
        await using var context = _dbContextProvider.CreatePublicDbContext();
        var empresa = await context.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == solicitud.EmpresaId);
        if (empresa == null || !empresa.FormularioOptimeHabilitado)
            throw new System.ComponentModel.DataAnnotations.ValidationException("El formulario de Optime no está disponible para esta empresa");
        
        // Validar solo propiedades requeridas
        var requiredProps = new[] { nameof(OptimeSolicitud.RazonSocial), nameof(OptimeSolicitud.CifNif), 
            nameof(OptimeSolicitud.DireccionFiscal), nameof(OptimeSolicitud.Poblacion), 
            nameof(OptimeSolicitud.Provincia), nameof(OptimeSolicitud.CodigoPostal),
            nameof(OptimeSolicitud.PersonaContacto), nameof(OptimeSolicitud.NifPersonaContacto),
            nameof(OptimeSolicitud.Telefono), nameof(OptimeSolicitud.Email) };
        
        var tipoSolicitud = typeof(OptimeSolicitud);
        foreach (var propName in requiredProps)
        {
            var prop = tipoSolicitud.GetProperty(propName);
            var valor = prop?.GetValue(solicitud) as string;
            if (string.IsNullOrWhiteSpace(valor))
            {
                throw new System.ComponentModel.DataAnnotations.ValidationException(
                    $"El campo '{propName}' es requerido");
            }
        }
        
        // Validar formatos específicos
        if (!System.Text.RegularExpressions.Regex.IsMatch(solicitud.CodigoPostal, @"^\d{5}$"))
            throw new System.ComponentModel.DataAnnotations.ValidationException("El código postal debe tener 5 dígitos");
        if (!System.Text.RegularExpressions.Regex.IsMatch(solicitud.Telefono, @"^[\+]?[0-9\s\(\)\-]{8,25}$"))
            throw new System.ComponentModel.DataAnnotations.ValidationException("El teléfono no es válido");
        if (!System.Text.RegularExpressions.Regex.IsMatch(solicitud.Email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$"))
            throw new System.ComponentModel.DataAnnotations.ValidationException("El email no es válido");
        
        // Validar campos opcionales si están presentes
        if (!string.IsNullOrWhiteSpace(solicitud.Cnae) && 
            !System.Text.RegularExpressions.Regex.IsMatch(solicitud.Cnae, @"^\d{1,10}$"))
            throw new System.ComponentModel.DataAnnotations.ValidationException("El CNAE debe ser numérico");
        
        // Validar IBAN - solo valida el formato "ES + 2 dígitos de control"
        // El resto del IBAN (número de cuenta) está en Ccc
        if (!string.IsNullOrWhiteSpace(solicitud.Iban))
        {
            var ibanNormalizado = System.Text.RegularExpressions.Regex.Replace(solicitud.Iban, @"[\s\-]", "").ToUpper();
            // Validar: 2 letras (país) + 2 dígitos (control)
            if (!System.Text.RegularExpressions.Regex.IsMatch(ibanNormalizado, @"^[A-Z]{2}\d{2}$"))
                throw new System.ComponentModel.DataAnnotations.ValidationException("El IBAN debe tener formato: País (2 letras) + Dígitos control (2 dígitos). Ej: ES91");
            solicitud.Iban = ibanNormalizado;
        }
        
        if (!string.IsNullOrWhiteSpace(solicitud.Ccc) && 
            !System.Text.RegularExpressions.Regex.IsMatch(solicitud.Ccc, @"^\d{20}$"))
            throw new System.ComponentModel.DataAnnotations.ValidationException("El Nº CCC debe tener 20 dígitos");
        
        // Validar SWIFT - normalizar a mayúsculas
        if (!string.IsNullOrWhiteSpace(solicitud.Swift))
        {
            var swiftNormalizado = solicitud.Swift.ToUpper().Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(swiftNormalizado, @"^[A-Z0-9]{8,11}$"))
                throw new System.ComponentModel.DataAnnotations.ValidationException("El SWIFT debe tener 8 u 11 caracteres");
            solicitud.Swift = swiftNormalizado;
        }
        
        solicitud.Id = 0;
        solicitud.FechaCreacion = DateTime.Now;
        solicitud.FechaModificacion = null;

        // Usar el mismo context para guardar
        await using var transaccion = await context.Database.BeginTransactionAsync();

        try
        {
            context.OptimeSolicitudes.Add(solicitud);
            await context.SaveChangesAsync();

            foreach (var doc in documentos)
            {
                doc.Id = 0;
                doc.SolicitudId = solicitud.Id;
                doc.EmpresaId = solicitud.EmpresaId;
                doc.FechaCreacion = DateTime.Now;
                context.OptimeDocumentos.Add(doc);
            }
            await context.SaveChangesAsync();
            await transaccion.CommitAsync();
        }
        catch (Exception ex)
        {
            await transaccion.RollbackAsync();
            // Re-lanzar con más contexto
            throw new System.ComponentModel.DataAnnotations.ValidationException(
                $"Error al guardar la solicitud: {ex.InnerException?.Message ?? ex.Message}", ex);
        }
    }

    public async Task<bool> ActualizarAsync(OptimeSolicitud solicitud)
    {
        Normalizar(solicitud);
        
        // Validar formatos
        if (!string.IsNullOrWhiteSpace(solicitud.Cnae) && 
            !System.Text.RegularExpressions.Regex.IsMatch(solicitud.Cnae, @"^\d{1,10}$"))
            throw new System.ComponentModel.DataAnnotations.ValidationException("El CNAE debe ser numérico");
        if (!string.IsNullOrWhiteSpace(solicitud.Iban) && 
            !System.Text.RegularExpressions.Regex.IsMatch(solicitud.Iban, @"^ES\d{2}$"))
            throw new System.ComponentModel.DataAnnotations.ValidationException("El IBAN debe tener el formato ES00");
        if (!string.IsNullOrWhiteSpace(solicitud.Ccc) && 
            !System.Text.RegularExpressions.Regex.IsMatch(solicitud.Ccc, @"^\d{20}$"))
            throw new System.ComponentModel.DataAnnotations.ValidationException("El Nº CCC debe tener 20 dígitos");
        
        await using var context = _dbContextProvider.CreateDbContext();
        var existente = await context.OptimeSolicitudes.FindAsync(solicitud.Id);
        if (existente == null)
            return false;

        var fechaCreacion = existente.FechaCreacion;
        context.Entry(existente).CurrentValues.SetValues(solicitud);
        existente.FechaCreacion = fechaCreacion;
        existente.FechaModificacion = DateTime.Now;

        await context.SaveChangesAsync();
        return true;
    }

    public async Task ReemplazarDocumentoAsync(int solicitudId, OptimeDocumento documento)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        var solicitud = await context.OptimeSolicitudes
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == solicitudId);
        
        if (solicitud == null)
            throw new System.ComponentModel.DataAnnotations.ValidationException("La solicitud no existe");

        var anteriores = await context.OptimeDocumentos
            .Where(d => d.SolicitudId == solicitudId && d.Tipo == documento.Tipo)
            .ToListAsync();
        context.OptimeDocumentos.RemoveRange(anteriores);

        documento.Id = 0;
        documento.SolicitudId = solicitudId;
        documento.EmpresaId = solicitud.EmpresaId;
        documento.FechaCreacion = DateTime.Now;
        context.OptimeDocumentos.Add(documento);
        await context.SaveChangesAsync();
    }

    public async Task<bool> EliminarAsync(int id)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        var existente = await context.OptimeSolicitudes.FindAsync(id);
        if (existente == null)
            return false;

        context.OptimeSolicitudes.Remove(existente);
        await context.SaveChangesAsync();
        return true;
    }

    private static void Normalizar(OptimeSolicitud s)
    {
        s.RazonSocial = s.RazonSocial.Trim();
        s.CifNif = s.CifNif.Trim().ToUpperInvariant();
        s.DireccionFiscal = s.DireccionFiscal.Trim();
        s.Poblacion = s.Poblacion.Trim();
        s.Provincia = s.Provincia.Trim();
        s.CodigoPostal = s.CodigoPostal.Trim();
        s.PersonaContacto = s.PersonaContacto.Trim();
        s.NifPersonaContacto = s.NifPersonaContacto.Trim().ToUpperInvariant();
        s.Telefono = s.Telefono.Trim();
        s.Email = s.Email.Trim();
        s.Cnae = Limpiar(s.Cnae);
        s.Iban = Limpiar(s.Iban)?.ToUpperInvariant();
        s.Ccc = Limpiar(s.Ccc);
        s.Swift = Limpiar(s.Swift)?.ToUpperInvariant();
        s.TitularCuenta = Limpiar(s.TitularCuenta);
    }

    private static string? Limpiar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
