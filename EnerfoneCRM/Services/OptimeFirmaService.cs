using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using Microsoft.EntityFrameworkCore;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.IO;

namespace EnerfoneCRM.Services;

public class OptimeFirmaService
{
    private const int DiasCaducidad = 7;
    private static readonly CultureInfo Es = new("es-ES");

    private readonly DbContextProvider _dbContextProvider;
    private readonly EmailService _emailService;
    private readonly UsuarioService _usuarioService;
    private readonly IConfiguration _configuration;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<OptimeFirmaService> _logger;
    private readonly FirmaTokenService _tokenService = new();

    public OptimeFirmaService(
        DbContextProvider dbContextProvider,
        EmailService emailService,
        UsuarioService usuarioService,
        IConfiguration configuration,
        IHttpContextAccessor httpContextAccessor,
        ILogger<OptimeFirmaService> logger)
    {
        _dbContextProvider = dbContextProvider;
        _emailService = emailService;
        _usuarioService = usuarioService;
        _configuration = configuration;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    /// <summary>Envía los tres documentos de alta (un email por documento).</summary>
    public async Task<ResultadoFirma> EnviarDocumentosAsync(int solicitudId, string? baseUrlAlternativa)
    {
        var errores = new List<string>();
        foreach (var tipo in OptimeFirma.Tipos)
        {
            var resultado = await EnviarDocumentoAsync(solicitudId, tipo, baseUrlAlternativa);
            if (!resultado.Exito) errores.Add($"{OptimeFirma.Titulo(tipo)}: {resultado.Mensaje}");
        }

        return errores.Count == 0
            ? new(true, "Documentos enviados a firma.")
            : new(false, string.Join(" | ", errores));
    }

    public async Task<ResultadoFirma> ProcesarAltaFirmadaAsync(int solicitudId, string? ipPublicaCliente = null)
    {
        try
        {
            // Primero, obtener la solicitud con contexto público para conocer la empresa
            int empresaId = 0;
            await using (var contextPublico = _dbContextProvider.CreatePublicDbContext())
            {
                var solicitudTemp = await contextPublico.OptimeSolicitudes.AsNoTracking().FirstOrDefaultAsync(s => s.Id == solicitudId);
                if (solicitudTemp == null) return new(false, "Solicitud no encontrada.");
                empresaId = solicitudTemp.EmpresaId;
            }
            
            // Luego, crear el contexto de firma con la empresa
            await using var context = _dbContextProvider.CreateFirmaDbContext(empresaId);
            var solicitud = await context.OptimeSolicitudes.AsNoTracking().FirstOrDefaultAsync(s => s.Id == solicitudId);
            if (solicitud == null) return new(false, "Solicitud no encontrada.");
            if (string.IsNullOrWhiteSpace(solicitud.Email) || !new EmailAddressAttribute().IsValid(solicitud.Email))
                return new(false, "La solicitud no tiene un email válido.");

            var documentoFirma = await context.OptimeDocumentos.AsNoTracking()
                .FirstOrDefaultAsync(d => d.SolicitudId == solicitudId && d.Tipo == OptimeDocumento.TipoFirma);
            if (documentoFirma?.Contenido is not { Length: > 0 } imagenFirma)
                return new(false, "La solicitud no tiene una firma válida.");

            var ahora = DateTime.Now;
            var ahoraUtc = ahora.ToUniversalTime();
            var ip = ObtenerIp(ipPublicaCliente);
            var registros = new List<OptimeFirma>();
            var adjuntos = new List<(byte[] Contenido, string NombreArchivo, string TipoMime)>();

            foreach (var tipo in OptimeFirma.Tipos)
            {
                _logger.LogInformation("Generando documento Optime tipo: {Tipo}", tipo);
                var original = GenerarDocumento(tipo, solicitud, ahora);
                var firmado = FirmarDocumento(tipo, original, solicitud, imagenFirma, ip, ahora);
                registros.Add(new OptimeFirma
                {
                    SolicitudId = solicitudId,
                    EmpresaId = solicitud.EmpresaId,
                    TipoDocumento = tipo,
                    ProcesoId = Guid.NewGuid().ToString("D"),
                    TokenHash = _tokenService.Hash(_tokenService.Generar()),
                    FechaCreacionUtc = ahoraUtc,
                    FechaCaducidadUtc = ahoraUtc,
                    FechaFirmaUtc = ahoraUtc,
                    Estado = EstadoSolicitudFirma.Firmado,
                    EmailDestinatario = solicitud.Email.Trim(),
                    NombreDestinatario = solicitud.PersonaContacto,
                    DocumentoOriginal = original,
                    DocumentoFirmado = firmado,
                    FirmaImagen = imagenFirma,
                    HashDocumentoOriginal = ContractSigningPdfService.CalcularHash(original),
                    HashDocumentoFirmado = ContractSigningPdfService.CalcularHash(firmado),
                    IpFirma = ip,
                    UserAgentFirma = _httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString()
                });
                adjuntos.Add((firmado, NombreArchivo(tipo, true), "application/pdf"));
            }

            context.OptimeFirmas.AddRange(registros);
            await context.SaveChangesAsync();
            _logger.LogInformation("Guardados {Count} registros de firma para solicitud {Id}", registros.Count, solicitudId);

            var errores = new List<string>();
            var configuracion = await ObtenerConfiguracionAsync(context);
            _logger.LogInformation("Enviando email a cliente: {Email}", solicitud.Email);
            var envioCliente = await _emailService.EnviarEmailConAdjuntosEnMemoriaAsync(
                context,
                solicitud.Email.Trim(),
                "Documentación firmada de alta Optime",
                PlantillaEmailFirma.CrearNotificacion(
                    configuracion,
                    "Documentación firmada de alta Optime",
                    solicitud.PersonaContacto,
                    $"Adjuntamos una copia de los tres documentos firmados para el alta del punto de venta {solicitud.RazonSocial}.",
                    [],
                    "Los documentos firmados se adjuntan a este correo."),
                adjuntos);
            if (!envioCliente.exito)
            {
                _logger.LogWarning("Error enviando email a cliente: {Mensaje}", envioCliente.mensaje);
                errores.Add($"Cliente: {envioCliente.mensaje}");
            }
            else
            {
                _logger.LogInformation("Email enviado a cliente exitosamente");
            }

            _logger.LogInformation("Obteniendo administradores activos para empresa {EmpresaId}", solicitud.EmpresaId);
            var administradores = await _usuarioService.ObtenerAdministradoresActivosAsync(context, solicitud.EmpresaId);
            if (administradores.Count == 0)
            {
                _logger.LogWarning("No hay administradores activos");
                errores.Add("No hay ningún usuario administrador activo con email.");
            }

            foreach (var administrador in administradores)
            {
                _logger.LogInformation("Enviando email a administrador: {Email}", administrador.Email);
                var envioAdministrador = await _emailService.EnviarEmailConAdjuntosEnMemoriaAsync(
                    context,
                    administrador.Email,
                    $"Nueva alta de usuario Optime: {solicitud.RazonSocial}",
                    PlantillaEmailFirma.CrearNotificacion(
                        configuracion,
                        $"Nueva alta de usuario Optime: {solicitud.RazonSocial}",
                        administrador.Nombre ?? administrador.NombreUsuario,
                        "Se ha dado de alta un nuevo usuario de Optime.",
                        [
                            ("Punto de venta", solicitud.RazonSocial),
                            ("Persona de contacto", solicitud.PersonaContacto),
                            ("Email", solicitud.Email)
                        ],
                        "Se adjuntan los tres documentos firmados."),
                    adjuntos);
                if (!envioAdministrador.exito)
                {
                    _logger.LogWarning("Error enviando email a administrador {Email}: {Mensaje}", administrador.Email, envioAdministrador.mensaje);
                    errores.Add($"Administrador {administrador.Email}: {envioAdministrador.mensaje}");
                }
                else
                {
                    _logger.LogInformation("Email enviado a administrador {Email} exitosamente", administrador.Email);
                }
            }

            var resultado = errores.Count == 0
                ? new ResultadoFirma(true, "Documentos firmados enviados al cliente y al administrador.")
                : new ResultadoFirma(false, string.Join(" | ", errores));
            
            _logger.LogInformation("Resultado final ProcesarAltaFirmadaAsync: Exito={Exito}, Mensaje={Mensaje}", resultado.Exito, resultado.Mensaje);
            return resultado;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Excepción en ProcesarAltaFirmadaAsync para solicitud {Id}: {ErrorMessage}", solicitudId, ex.Message);
            throw;
        }
    }

    public async Task<ResultadoFirma> EnviarDocumentoAsync(int solicitudId, string tipo, string? baseUrlAlternativa)
    {
        if (!OptimeFirma.Tipos.Contains(tipo)) return new(false, "Tipo de documento no válido.");

        await using var context = _dbContextProvider.CreateDbContext();
        var solicitud = await context.OptimeSolicitudes.AsNoTracking().FirstOrDefaultAsync(s => s.Id == solicitudId);
        if (solicitud == null) return new(false, "Solicitud no encontrada.");
        if (string.IsNullOrWhiteSpace(solicitud.Email) || !new EmailAddressAttribute().IsValid(solicitud.Email))
            return new(false, "La solicitud no tiene un email válido.");
        if (await context.OptimeFirmas.AnyAsync(f =>
                f.SolicitudId == solicitudId &&
                f.TipoDocumento == tipo &&
                f.Estado == EstadoSolicitudFirma.Firmado))
            return new(false, "El documento ya está firmado y no se puede reenviar.");

        byte[] original;
        try
        {
            original = GenerarDocumento(tipo, solicitud, DateTime.Now);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generando documento Optime {Tipo} para solicitud {Id}", tipo, solicitudId);
            return new(false, ex is ValidationException ? ex.Message : "No se pudo generar el documento.");
        }

        var anteriores = await context.OptimeFirmas
            .Where(f => f.SolicitudId == solicitudId && f.TipoDocumento == tipo && f.Estado != EstadoSolicitudFirma.Firmado && f.Estado != EstadoSolicitudFirma.Cancelado)
            .ToListAsync();
        foreach (var anterior in anteriores) anterior.Estado = EstadoSolicitudFirma.Cancelado;

        var ahora = DateTime.UtcNow;
        var token = _tokenService.Generar();
        var firma = new OptimeFirma
        {
            SolicitudId = solicitudId,
            EmpresaId = solicitud.EmpresaId,
            TipoDocumento = tipo,
            ProcesoId = Guid.NewGuid().ToString("D"),
            TokenHash = _tokenService.Hash(token),
            FechaCreacionUtc = ahora,
            FechaCaducidadUtc = ahora.AddDays(DiasCaducidad),
            Estado = EstadoSolicitudFirma.Enviado,
            EmailDestinatario = solicitud.Email.Trim(),
            NombreDestinatario = solicitud.PersonaContacto,
            DocumentoOriginal = original,
            HashDocumentoOriginal = ContractSigningPdfService.CalcularHash(original)
        };
        context.OptimeFirmas.Add(firma);
        await context.SaveChangesAsync();

        var url = $"{ObtenerBaseUrl(baseUrlAlternativa)}/firma-optime/{Uri.EscapeDataString(token)}";
        var titulo = OptimeFirma.Titulo(tipo);
        var email = await _emailService.EnviarEmailFirmaAsync(
            context,
            firma.EmailDestinatario,
            $"{titulo} - pendiente de firma",
            solicitud.PersonaContacto,
            $"Tiene disponible para su firma el documento {titulo} correspondiente al alta del punto de venta {solicitud.RazonSocial}.",
            "Consultar y firmar documento",
            url,
            firma.FechaCaducidadUtc);
        if (!email.exito)
        {
            firma.ErrorEnvio = email.mensaje.Length > 500 ? email.mensaje[..500] : email.mensaje;
            await context.SaveChangesAsync();
            return new(false, $"No se pudo enviar el email: {email.mensaje}", url);
        }

        return new(true, "Documento enviado a firma.", url);
    }

    public async Task<List<OptimeFirma>> ObtenerUltimasFirmasAsync(int solicitudId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        var firmas = await context.OptimeFirmas.AsNoTracking()
            .Where(f => f.SolicitudId == solicitudId)
            .Select(f => new OptimeFirma
            {
                Id = f.Id,
                SolicitudId = f.SolicitudId,
                TipoDocumento = f.TipoDocumento,
                FechaCreacionUtc = f.FechaCreacionUtc,
                FechaCaducidadUtc = f.FechaCaducidadUtc,
                FechaFirmaUtc = f.FechaFirmaUtc,
                Estado = f.Estado,
                EmailDestinatario = f.EmailDestinatario,
                ErrorEnvio = f.ErrorEnvio,
                IpFirma = f.IpFirma,
                HashDocumentoFirmado = f.HashDocumentoFirmado
            })
            .ToListAsync();

        foreach (var f in firmas.Where(f => f.Estado != EstadoSolicitudFirma.Firmado && f.Estado != EstadoSolicitudFirma.Cancelado && f.FechaCaducidadUtc <= DateTime.UtcNow))
            f.Estado = EstadoSolicitudFirma.Caducado;

        return firmas
            .GroupBy(f => f.TipoDocumento)
            .Select(g => g.OrderByDescending(f => f.Estado == EstadoSolicitudFirma.Firmado)
                .ThenByDescending(f => f.FechaCreacionUtc)
                .First())
            .ToList();
    }

    public async Task<(byte[]? Contenido, string? Nombre)> ObtenerDocumentoPrivadoAsync(int firmaId, bool firmado)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        var firma = await context.OptimeFirmas.AsNoTracking().FirstOrDefaultAsync(f => f.Id == firmaId);
        if (firma == null) return (null, null);
        var contenido = firmado ? firma.DocumentoFirmado : firma.DocumentoOriginal;
        return contenido == null ? (null, null) : (contenido, NombreArchivo(firma.TipoDocumento, firmado));
    }

    public async Task<OptimeFirma?> ObtenerPorTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 256) return null;
        if (!await _dbContextProvider.ResolverEmpresaFirmaAsync<OptimeFirma>(token)) return null;

        await using var context = _dbContextProvider.CreateDbContext();
        var hash = _tokenService.Hash(token);
        var firma = await context.OptimeFirmas.FirstOrDefaultAsync(f => f.TokenHash == hash);
        if (firma == null || firma.Estado is EstadoSolicitudFirma.Cancelado or EstadoSolicitudFirma.Caducado) return null;

        if (firma.Estado != EstadoSolicitudFirma.Firmado && firma.FechaCaducidadUtc <= DateTime.UtcNow)
        {
            firma.Estado = EstadoSolicitudFirma.Caducado;
            await context.SaveChangesAsync();
            return null;
        }

        if (firma.Estado == EstadoSolicitudFirma.Enviado)
        {
            firma.Estado = EstadoSolicitudFirma.EnProceso;
            if (string.IsNullOrWhiteSpace(firma.IpFirma))
            {
                var ipSolicitud = ObtenerIp();
                if (!string.IsNullOrWhiteSpace(ipSolicitud))
                    firma.IpFirma = ipSolicitud;
            }
            await context.SaveChangesAsync();
        }

        return firma;
    }

    public async Task<ResultadoFirma> CompletarFirmaAsync(string token, byte[] imagenFirma, string? ipPublicaCliente = null)
    {
        if (imagenFirma.Length == 0 || imagenFirma.Length > 2 * 1024 * 1024)
            return new(false, "La firma no es válida.");
        if (string.IsNullOrWhiteSpace(token) || token.Length > 256)
            return new(false, "El enlace no es válido o ha caducado.");

        if (!await _dbContextProvider.ResolverEmpresaFirmaAsync<OptimeFirma>(token)) return new(false, "El enlace no es valido.");
        await using var context = _dbContextProvider.CreateDbContext();
        var hash = _tokenService.Hash(token);
        var firma = await context.OptimeFirmas.FirstOrDefaultAsync(f => f.TokenHash == hash);
        if (firma == null || firma.Estado is not (EstadoSolicitudFirma.Enviado or EstadoSolicitudFirma.EnProceso) || firma.FechaCaducidadUtc <= DateTime.UtcNow)
            return new(false, "El enlace no es válido o ha caducado.");

        var solicitud = await context.OptimeSolicitudes.AsNoTracking().FirstOrDefaultAsync(s => s.Id == firma.SolicitudId);
        if (solicitud == null) return new(false, "Solicitud no encontrada.");

        var ip = ObtenerIp(ipPublicaCliente);
        if (string.IsNullOrWhiteSpace(ip)) ip = ObtenerIp(firma.IpFirma);
        var fechaFirmaUtc = DateTime.UtcNow;
        var fechaFirmaLocal = fechaFirmaUtc.ToLocalTime();
        var firmado = FirmarDocumento(firma.TipoDocumento, firma.DocumentoOriginal, solicitud, imagenFirma, ip, fechaFirmaLocal);

        firma.DocumentoFirmado = firmado;
        firma.HashDocumentoFirmado = ContractSigningPdfService.CalcularHash(firmado);
        firma.FirmaImagen = imagenFirma;
        firma.Estado = EstadoSolicitudFirma.Firmado;
        firma.FechaFirmaUtc = fechaFirmaUtc;
        firma.IpFirma = ip;
        firma.UserAgentFirma = _httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString();
        await context.SaveChangesAsync();

        return new(true, "Documento firmado correctamente.");
    }

    public static string NombreArchivo(string tipo, bool firmado)
    {
        var baseNombre = tipo switch
        {
            OptimeFirma.TipoContrato => "contrato-colaboracion-optime",
            OptimeFirma.TipoAdenda => "adenda-adhesion-pdv",
            _ => "codigo-buenas-practicas"
        };
        return firmado ? $"{baseNombre}-firmado.pdf" : $"{baseNombre}.pdf";
    }

    private static async Task<ConfiguracionEmpresa> ObtenerConfiguracionAsync(ApplicationDbContext context) =>
        await context.ConfiguracionesEmpresa.AsNoTracking().FirstOrDefaultAsync() ?? new ConfiguracionEmpresa();

    private string ObtenerBaseUrl(string? alternativa)
    {
        var baseUrl = _configuration["PublicSigning:BaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            var request = _httpContextAccessor.HttpContext?.Request;
            baseUrl = request != null ? $"{request.Scheme}://{request.Host}" : alternativa;
        }
        return (baseUrl ?? string.Empty).TrimEnd('/');
    }

    private string ObtenerIp(string? ipNavegador = null) =>
        FirmaIpResolver.ObtenerIpPublica(_httpContextAccessor.HttpContext, ipNavegador);

    // ---------- Generación de PDF sobre las plantillas de Resources ----------

    internal static byte[] GenerarDocumento(string tipo, OptimeSolicitud s, DateTime fecha)
    {
        if (!OptimeFirma.Tipos.Contains(tipo))
            throw new ArgumentException("Tipo de documento no válido.", nameof(tipo));

        var plantilla = tipo switch
        {
            OptimeFirma.TipoContrato => "optime_contrato_colaboracion.pdf",
            OptimeFirma.TipoAdenda => "optime_adenda_mayorista.pdf",
            _ => "optime_codigo_buenas_practicas.pdf"
        };

        using var document = PdfReader.Open(Path.Combine(AppContext.BaseDirectory, "Resources", plantilla), PdfDocumentOpenMode.Modify);
        EliminarCamposFormulario(document);

        switch (tipo)
        {
            case OptimeFirma.TipoContrato: RellenarContrato(document, s, fecha); break;
            case OptimeFirma.TipoAdenda: RellenarAdenda(document, s, fecha); break;
            default: RellenarCodigoBuenasPracticas(document, s, fecha); break;
        }

        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    internal static byte[] FirmarDocumento(string tipo, byte[] original, OptimeSolicitud s, byte[] firma, string? ip, DateTime fecha)
    {
        using var origen = new MemoryStream(original);
        using var document = PdfReader.Open(origen, PdfDocumentOpenMode.Modify);
        switch (tipo)
        {
            case OptimeFirma.TipoContrato when document.PageCount == 25:
                DibujarFirma(document.Pages[11], firma, 294, 415, 155, 60);
                DibujarFirma(document.Pages[17], firma, 298, 175, 155, 60);
                DibujarFirma(document.Pages[24], firma, 294, 474, 155, 60);
                break;
            // Los enlaces pendientes conservan el contrato anterior que recibió el firmante.
            case OptimeFirma.TipoContrato when document.PageCount == 19:
                DibujarFirma(document.Pages[8], firma, 298, 115, 150, 65);
                DibujarFirma(document.Pages[18], firma, 321, 509, 150, 65);
                break;
            case OptimeFirma.TipoContrato:
                throw new InvalidOperationException("La versión del contrato Optime no es compatible con la firma.");
            case OptimeFirma.TipoAdenda:
                DibujarFirma(document.Pages[2], firma, 120, 458, 160, 42);
                break;
            case OptimeFirma.TipoCodigoBuenasPracticas:
                DibujarFirma(document.Pages[0], firma, 135, 405, 160, 55);
                break;
            default:
                throw new ArgumentException("Tipo de documento no válido.", nameof(tipo));
        }

        EstamparPieFirma(document, s, firma, ip, OptimeFirma.Titulo(tipo), fecha,
            pieCompacto: tipo == OptimeFirma.TipoContrato && document.PageCount == 25);
        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    private static void RellenarContrato(PdfDocument document, OptimeSolicitud s, DateTime fecha)
    {
        Validator.ValidateObject(s, new ValidationContext(s), validateAllProperties: true);
        if (document.PageCount != 25)
            throw new InvalidOperationException("La plantilla del contrato Optime debe ser la versión de octubre de 2026 (25 páginas).");

        var domicilio = $"{s.DireccionFiscal}, {s.CodigoPostal} {s.Poblacion} ({s.Provincia})";
        using (var g = XGraphics.FromPdfPage(document.Pages[0], XGraphicsPdfPageOptions.Append))
        {
            EscribirEnEspacios(g, s.Poblacion, (102, 132, 145));
            EscribirEnEspacios(g, fecha.ToString("dd"), (265, 132, 20));
            EscribirEnEspacios(g, fecha.ToString("MMMM", Es), (305, 132, 118));
            EscribirEnEspacios(g, fecha.ToString("yy"), (451, 132, 35));
            EscribirEnEspacios(g, s.PersonaContacto, (188, 340, 315));
            EscribirEnEspacios(g, s.NifPersonaContacto, (245, 355, 60));
            EscribirEnEspacios(g, s.RazonSocial, (350, 449, 153));
            EscribirEnEspacios(g, s.CifNif, (154, 464, 71));
            EscribirEnEspacios(g, domicilio, (347, 464, 156), (114, 485, 364));
            EscribirEnEspacios(g, s.Email, (85, 587, 418));
        }
        foreach (var (pagina, y, yFirmante) in new[] { (11, 396d, 548d), (17, 150d, 325d), (24, 450d, 625d) })
        {
            using var g = XGraphics.FromPdfPage(document.Pages[pagina], XGraphicsPdfPageOptions.Append);
            EscribirEnEspacios(g, s.RazonSocial,
                (298, y, 205), (298, y + 10, 205));
            EscribirEnEspacios(g, s.PersonaContacto, (298, yFirmante, 205), (298, yFirmante + 12, 205));
        }
    }
    private static void RellenarAdenda(PdfDocument document, OptimeSolicitud s, DateTime fecha)
    {
        using (var g = XGraphics.FromPdfPage(document.Pages[0], XGraphicsPdfPageOptions.Append))
        {
            Escribir(g, s.PersonaContacto, 128, 191, 122, negrita: true);
        }

        using (var g = XGraphics.FromPdfPage(document.Pages[2], XGraphicsPdfPageOptions.Append))
        {
            Escribir(g, s.RazonSocial, 168, 196, 370);
            Escribir(g, $"{s.DireccionFiscal}, {s.CodigoPostal} {s.Poblacion} ({s.Provincia})", 104, 211, 434);
            Escribir(g, s.Telefono, 142, 226, 396);
            g.DrawRectangle(XBrushes.White, 304, 339, 130, 16);
            Escribir(g, $"Sevilla {fecha.ToString("d 'de' MMMM 'del' yyyy", Es)}.", 306, 351, 230, negrita: true);
            Escribir(g, s.PersonaContacto, 222, 527, 316);
            Escribir(g, s.NifPersonaContacto, 80, 542, 200);
        }

    }

    private static void RellenarCodigoBuenasPracticas(PdfDocument document, OptimeSolicitud s, DateTime fecha)
    {
        using (var g = XGraphics.FromPdfPage(document.Pages[0], XGraphicsPdfPageOptions.Append))
        {
            g.DrawRectangle(XBrushes.White, 118, 347, 180, 16);
            Escribir(g, $"Sevilla a {fecha.ToString("d 'de' MMMM 'de' yyyy", Es)}", 121, 359, 250, tamano: 11);
            Escribir(g, $"{s.NifPersonaContacto} - {s.PersonaContacto}", 118, 508, 400, tamano: 11);
        }

    }

    private static void EscribirEnEspacios(XGraphics g, string? texto, params (double X, double Y, double Ancho)[] espacios)
    {
        if (string.IsNullOrWhiteSpace(texto)) return;
        var palabras = texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (var tamano = 10d; tamano >= 6; tamano -= 0.5)
        {
            var fuente = new XFont("Arial", tamano, XFontStyle.Regular);
            var lineas = new List<string>();
            var indice = 0;
            foreach (var espacio in espacios)
            {
                var linea = string.Empty;
                while (indice < palabras.Length)
                {
                    var candidata = linea.Length == 0 ? palabras[indice] : $"{linea} {palabras[indice]}";
                    if (g.MeasureString(candidata, fuente).Width > espacio.Ancho) break;
                    linea = candidata;
                    indice++;
                }
                lineas.Add(linea);
            }
            if (indice != palabras.Length) continue;
            for (var i = 0; i < espacios.Length; i++)
                g.DrawString(lineas[i], fuente, XBrushes.Black, new XPoint(espacios[i].X, espacios[i].Y));
            return;
        }
        throw new ValidationException($"El texto «{texto}» no cabe en el campo del contrato Optime. Abrevia este dato antes de generar el documento.");
    }

    private static void Escribir(XGraphics g, string? texto, double x, double yBase, double anchoMax, double tamano = 10, bool negrita = false)
    {
        if (string.IsNullOrWhiteSpace(texto)) return;
        texto = texto.Replace('\r', ' ').Replace('\n', ' ').Trim();
        var estilo = negrita ? XFontStyle.Bold : XFontStyle.Regular;
        var fuente = new XFont("Arial", tamano, estilo);
        while (g.MeasureString(texto, fuente).Width > anchoMax && tamano > 6)
        {
            tamano -= 0.5;
            fuente = new XFont("Arial", tamano, estilo);
        }
        g.DrawString(texto, fuente, XBrushes.Black, new XPoint(x, yBase));
    }

    private static void DibujarFirma(PdfPage pagina, byte[] firma, double x, double y, double ancho, double alto)
    {
        using var g = XGraphics.FromPdfPage(pagina, XGraphicsPdfPageOptions.Append);
        using var imagen = XImage.FromStream(() => new MemoryStream(firma));
        var escala = Math.Min(ancho / imagen.PointWidth, alto / imagen.PointHeight);
        var w = imagen.PointWidth * escala;
        var h = imagen.PointHeight * escala;
        g.DrawImage(imagen, x + (ancho - w) / 2, y + (alto - h) / 2, w, h);
    }

    private static void EstamparPieFirma(PdfDocument document, OptimeSolicitud s, byte[] firma, string? ip, string titulo, DateTime fechaFirma, bool pieCompacto = false)
    {
        var fuente = new XFont("Arial", 7, XFontStyle.Bold);
        var fondo = new XSolidBrush(XColor.FromArgb(240, 230, 255));
        foreach (var pagina in document.Pages)
        {
            using var g = XGraphics.FromPdfPage(pagina, XGraphicsPdfPageOptions.Append);
            var y = pagina.Height.Point - (pieCompacto ? 30 : 48);
            g.DrawRectangle(fondo, 42, y, pagina.Width.Point - 84, pieCompacto ? 28 : 42);
            if (pieCompacto)
            {
                Escribir(g, $"Firmado por: {s.PersonaContacto} ({s.NifPersonaContacto}) - {s.RazonSocial}", 50, y + 8, pagina.Width.Point - 152, tamano: 7);
                Escribir(g, $"IP de firma: {ip ?? "-"}", 50, y + 16, pagina.Width.Point - 152, tamano: 7);
                Escribir(g, $"Fecha y hora de firma: {fechaFirma:dd/MM/yyyy HH:mm:ss} | {titulo}", 50, y + 24, pagina.Width.Point - 152, tamano: 7);
            }
            else
            {
                g.DrawString($"Firmado por: {s.PersonaContacto} ({s.NifPersonaContacto}) - {s.RazonSocial}", fuente, XBrushes.Black, new XPoint(50, y + 10));
                g.DrawString($"IP de firma: {ip ?? "-"}", fuente, XBrushes.Black, new XPoint(50, y + 21));
                g.DrawString($"Fecha y hora de firma: {fechaFirma:dd/MM/yyyy HH:mm:ss} | {titulo}", fuente, XBrushes.Black, new XPoint(50, y + 32));
            }
            using var imagen = XImage.FromStream(() => new MemoryStream(firma));
            var escala = Math.Min((pieCompacto ? 50 : 80) / imagen.PointWidth, (pieCompacto ? 22 : 34) / imagen.PointHeight);
            g.DrawImage(imagen, pagina.Width.Point - 46 - imagen.PointWidth * escala, y + 4, imagen.PointWidth * escala, imagen.PointHeight * escala);
        }
    }

    private static void EliminarCamposFormulario(PdfDocument document)
    {
        document.Internals.Catalog.Elements.Remove("/AcroForm");
        foreach (var pagina in document.Pages)
        {
            var anotaciones = pagina.Annotations;
            for (var i = anotaciones.Count - 1; i >= 0; i--)
            {
                if (anotaciones[i].Elements.GetName("/Subtype") == "/Widget")
                    anotaciones.Remove(anotaciones[i]);
            }
        }
    }
}
