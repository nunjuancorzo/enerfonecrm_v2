using System.Net;
using System.ComponentModel.DataAnnotations;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using Microsoft.EntityFrameworkCore;

namespace EnerfoneCRM.Services;

public sealed record SolicitudFirmaPublicaDto(
    string ProcesoId,
    string NombreCliente,
    string TipoContrato,
    string ReferenciaContrato,
    string Estado,
    DateTime FechaCaducidadUtc,
    int DocumentoOriginalId,
    int? DocumentoFirmadoId);

public sealed record ResultadoFirma(bool Exito, string Mensaje, string? Url = null);

public class FirmaService
{
    internal const int MaxDocumentoFirmaManualBytes = 10 * 1024 * 1024;
    private const string TipoDocumentoFirmaManual = "DocumentoFirmaManual";
    private const int TokenExpirationDays = 2;
    private readonly DbContextProvider _dbContextProvider;
    private readonly EmailService _emailService;
    private readonly ContractSigningPdfService _pdfService;
    private readonly IConfiguration _configuration;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<FirmaService> _logger;
    private readonly FirmaTokenService _tokenService = new();

    public FirmaService(
        DbContextProvider dbContextProvider,
        EmailService emailService,
        ContractSigningPdfService pdfService,
        IConfiguration configuration,
        IHttpContextAccessor httpContextAccessor,
        ILogger<FirmaService> logger)
    {
        _dbContextProvider = dbContextProvider;
        _emailService = emailService;
        _pdfService = pdfService;
        _configuration = configuration;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public async Task<ResultadoFirma> CrearSolicitudAsync(int contratoId, bool esEnvioAutomatico = false)
    {
        if (!_configuration.GetValue("PublicSigning:Enabled", true))
        {
            return new(false, "La firma publica esta desactivada.");
        }

        await using var context = _dbContextProvider.CreateDbContext();
        var configuracionEmpresa = await context.ConfiguracionesEmpresa.FirstOrDefaultAsync();
        if (esEnvioAutomatico && configuracionEmpresa != null && !configuracionEmpresa.EnvioDocumentosFirmaAutomatico)
        {
            return new(false, "El envío automático de documentos a firma está desactivado en la configuración de la empresa.");
        }

        var expirationDays = TokenExpirationDays;
        if (expirationDays < 1 || expirationDays > 365)
        {
            return new(false, "La caducidad configurada no es valida.");
        }

        var contrato = await context.Contratos.FirstOrDefaultAsync(c => c.Id == contratoId);
        if (contrato == null)
        {
            return new(false, "Contrato no encontrado.");
        }

        var cliente = contrato.IdCliente.HasValue
            ? await context.Clientes.FirstOrDefaultAsync(c => c.Id == contrato.IdCliente.Value)
            : null;
        var email = cliente?.Email;
        if (cliente == null && string.IsNullOrWhiteSpace(contrato.NombreCliente))
        {
            return new(false, "El contrato no tiene un cliente asociado.");
        }

        if (string.IsNullOrWhiteSpace(email) || !new EmailAddressAttribute().IsValid(email))
        {
            return new(false, "El cliente no tiene un email valido.");
        }

        var documentoOriginal = await _pdfService.GenerarDocumentoOriginalAsync(contrato, cliente);
        var ahora = DateTime.UtcNow;
        var token = _tokenService.Generar();
        var solicitudActiva = await context.SolicitudesFirma
            .Where(s => s.ContratoId == contratoId && (s.Estado == EstadoSolicitudFirma.Enviado || s.Estado == EstadoSolicitudFirma.Pendiente || s.Estado == EstadoSolicitudFirma.EnProceso))
            .ToListAsync();
        var esReenvio = solicitudActiva.Count > 0;
        foreach (var anterior in solicitudActiva)
        {
            anterior.Estado = EstadoSolicitudFirma.Cancelado;
        }

        var documento = new FicheroContrato
        {
            IdContrato = contratoId,
            TipoFichero = "DocumentoFirmaOriginal",
            NombreFichero = $"contrato-{contratoId}-original.pdf",
            Fichero = documentoOriginal
        };
        context.FicherosContratos.Add(documento);
        await context.SaveChangesAsync();

        var solicitud = new SolicitudFirma
        {
            ContratoId = contratoId,
            ProcesoId = Guid.NewGuid().ToString("D"),
            TokenHash = _tokenService.Hash(token),
            FechaCreacionUtc = ahora,
            FechaCaducidadUtc = ahora.AddDays(expirationDays),
            Estado = EstadoSolicitudFirma.Enviado,
            EmailDestinatario = email.Trim(),
            NombreDestinatario = cliente?.Nombre ?? contrato.NombreCliente,
            DocumentoOriginalId = documento.Id,
            HashDocumentoOriginal = ContractSigningPdfService.CalcularHash(documentoOriginal)
        };
        context.SolicitudesFirma.Add(solicitud);
        await context.SaveChangesAsync();

        await RegistrarEventoAsync(solicitud.Id, esReenvio ? "EmailReenviado" : "SolicitudCreada", null, "OK", null);
        var url = ConstruirUrl(token);
        var nombre = WebUtility.HtmlEncode(solicitud.NombreDestinatario ?? "cliente");
        var emailResult = await _emailService.EnviarEmailFirmaAsync(
            solicitud.EmailDestinatario,
            "Documentacion pendiente de firma",
            solicitud.NombreDestinatario ?? "cliente",
            "Tienes disponible la documentación correspondiente a tu contratación.",
            "Consultar y firmar documentación",
            url,
            solicitud.FechaCaducidadUtc);
        await RegistrarEventoAsync(solicitud.Id, "EmailEnviado", null, emailResult.exito ? "OK" : "ERROR", emailResult.mensaje);

        if (!emailResult.exito)
        {
            return new(false, $"Solicitud creada, pero no se pudo enviar el email: {emailResult.mensaje}");
        }

        return new(true, "Documentacion enviada al cliente.", url);
    }

    public async Task<SolicitudFirmaPublicaDto?> ObtenerSolicitudPublicaAsync(string token)
    {
        if (!_configuration.GetValue("PublicSigning:Enabled", true))
        {
            return null;
        }

        await using var context = await _dbContextProvider.CreateFirmaPublicaDbContextAsync<SolicitudFirma>(token);
        if (context == null) return null;

        var solicitud = await ObtenerSolicitudValidaAsync(context, token);
        if (solicitud == null)
        {
            return null;
        }

        var contrato = await context.Contratos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == solicitud.ContratoId);
        if (contrato == null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(solicitud.IpFirma))
        {
            var ipSolicitud = ObtenerIp();
            if (!string.IsNullOrWhiteSpace(ipSolicitud)) solicitud.IpFirma = ipSolicitud;
        }

        var cambioEstado = solicitud.Estado is EstadoSolicitudFirma.Enviado or EstadoSolicitudFirma.Pendiente;
        if (cambioEstado)
        {
            solicitud.Estado = EstadoSolicitudFirma.EnProceso;
        }
        await RegistrarEventoAsync(solicitud.Id, "EnlaceAbierto", null, "OK", cambioEstado ? solicitud.Estado : null, context);

        return new SolicitudFirmaPublicaDto(
            solicitud.ProcesoId,
            solicitud.NombreDestinatario ?? contrato.NombreCliente ?? "cliente",
            contrato.Tipo ?? string.Empty,
            contrato.IdContratoExterno ?? contrato.Id.ToString(),
            solicitud.Estado,
            solicitud.FechaCaducidadUtc,
            solicitud.DocumentoOriginalId,
            solicitud.DocumentoFirmadoId);
    }

    public async Task<(byte[]? Contenido, string? Nombre, string Mensaje)> ObtenerDocumentoPublicoAsync(string token, int documentoId)
    {
        await using var context = await _dbContextProvider.CreateFirmaPublicaDbContextAsync<SolicitudFirma>(token);
        var solicitud = context == null ? null : await ObtenerSolicitudValidaAsync(context, token);
        if (context == null || solicitud == null)
        {
            return (null, null, "El enlace no es valido o ha caducado.");
        }

        var documentoPermitido = documentoId == solicitud.DocumentoOriginalId || documentoId == solicitud.DocumentoFirmadoId;
        if (!documentoPermitido)
        {
            return (null, null, "Documento no disponible.");
        }

        var documento = await context.FicherosContratos.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == documentoId && f.IdContrato == solicitud.ContratoId);
        if (documento == null)
        {
            return (null, null, "Documento no encontrado.");
        }

        await RegistrarEventoAsync(solicitud.Id, "DocumentoConsultado", documentoId, "OK", null, context);
        return (documento.Fichero, documento.NombreFichero, "OK");
    }

    public async Task<ResultadoFirma> CompletarFirmaAsync(string token, bool aceptaDocumentacion, byte[] firma, string? ipPublicaCliente = null)
    {
        if (!aceptaDocumentacion)
        {
            return new(false, "Debe aceptar la documentacion antes de firmar.");
        }

        if (firma.Length == 0 || firma.Length > 2 * 1024 * 1024)
        {
            return new(false, "La firma no es valida.");
        }

        await using var context = await _dbContextProvider.CreateFirmaPublicaDbContextAsync<SolicitudFirma>(token);
        var actual = context == null ? null : await ObtenerSolicitudValidaAsync(context, token, sinSeguimiento: true);
        if (context == null || actual == null)
        {
            return new(false, "El enlace no es valido o ha caducado.");
        }

        await using var transaction = await context.Database.BeginTransactionAsync();
        var solicitudId = actual.Id;
        actual = await context.SolicitudesFirma.FirstOrDefaultAsync(s => s.Id == solicitudId);
        if (actual == null || actual.Estado != EstadoSolicitudFirma.EnProceso || actual.FechaCaducidadUtc <= DateTime.UtcNow)
        {
            return new(false, "La solicitud ya no esta disponible.");
        }

        var contrato = await context.Contratos.FirstOrDefaultAsync(c => c.Id == actual.ContratoId);
        var cliente = contrato?.IdCliente == null ? null : await context.Clientes.FirstOrDefaultAsync(c => c.Id == contrato.IdCliente.Value);
        var original = await context.FicherosContratos.FirstOrDefaultAsync(f => f.Id == actual.DocumentoOriginalId && f.IdContrato == actual.ContratoId);
        if (contrato == null || original == null)
        {
            return new(false, "No se encontro la documentacion de la solicitud.");
        }

        var ipFirma = ObtenerIp(ipPublicaCliente);
        if (string.IsNullOrWhiteSpace(ipFirma)) ipFirma = ObtenerIp(actual.IpFirma);
        var fechaFirmaUtc = DateTime.UtcNow;
        var firmado = await _pdfService.GenerarDocumentoFirmadoAsync(context, contrato, cliente, firma, ipFirma, fechaFirmaUtc);
        var documentoFirmado = new FicheroContrato
        {
            IdContrato = actual.ContratoId,
            TipoFichero = "DocumentoFirmaFirmado",
            NombreFichero = $"contrato-{actual.ContratoId}-firmado.pdf",
            Fichero = firmado
        };
        context.FicherosContratos.Add(documentoFirmado);
        await context.SaveChangesAsync();
        actual.Estado = EstadoSolicitudFirma.Firmado;
        actual.FechaAceptacionUtc = fechaFirmaUtc;
        actual.FechaFirmaUtc = fechaFirmaUtc;
        actual.FirmaImagen = firma;
        actual.DocumentoFirmadoId = documentoFirmado.Id;
        actual.HashDocumentoFirmado = ContractSigningPdfService.CalcularHash(firmado);
        actual.IpFirma = ipFirma;
        actual.UserAgentFirma = ObtenerUserAgent();
        if (contrato.Estado == "Pte Firma")
        {
            contrato.Estado = "Pte Validación";
            contrato.FechaModificacion = DateTime.Now;
        }

        await RegistrarEventoAsync(actual.Id, "FirmaCompletada", documentoFirmado.Id, "OK", null, context);
        await transaction.CommitAsync();
        return new(true, "La documentacion se ha firmado correctamente.");
    }

    public async Task<ResultadoFirma> CancelarSolicitudAsync(int contratoId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        var solicitudes = await context.SolicitudesFirma
            .Where(s => s.ContratoId == contratoId && (s.Estado == EstadoSolicitudFirma.Enviado || s.Estado == EstadoSolicitudFirma.Pendiente || s.Estado == EstadoSolicitudFirma.EnProceso))
            .ToListAsync();
        if (solicitudes.Count == 0)
        {
            return new(false, "No hay una solicitud pendiente.");
        }

        foreach (var solicitud in solicitudes)
        {
            solicitud.Estado = EstadoSolicitudFirma.Cancelado;
        }

        await context.SaveChangesAsync();
        foreach (var solicitud in solicitudes)
        {
            await RegistrarEventoAsync(solicitud.Id, "SolicitudCancelada", null, "OK", null);
        }

        return new(true, "Solicitud cancelada.");
    }

    public async Task<SolicitudFirma?> ObtenerUltimaSolicitudAsync(int contratoId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        return await context.SolicitudesFirma.AsNoTracking()
            .Where(s => s.ContratoId == contratoId)
            .OrderByDescending(s => s.FechaCreacionUtc)
            .FirstOrDefaultAsync();
    }

    public async Task<HashSet<int>> ObtenerContratosFirmadosAsync(IEnumerable<int> contratoIds)
    {
        var ids = contratoIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new HashSet<int>();
        }

        await using var context = _dbContextProvider.CreateDbContext();
        var firmados = await context.SolicitudesFirma.AsNoTracking()
            .Where(s => ids.Contains(s.ContratoId) && s.Estado == EstadoSolicitudFirma.Firmado)
            .Select(s => s.ContratoId)
            .Distinct()
            .ToListAsync();
        return firmados.ToHashSet();
    }

    public async Task<ResultadoFirma> CrearSolicitudColaboradorAsync(int usuarioId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        if (!context.EsSuperAdmin) return new(false, "Solo superadmin puede enviar documentación a firmar.");
        return await CrearSolicitudColaboradorAsync(context, usuarioId);
    }

    internal async Task<ResultadoFirma> CrearSolicitudColaboradorAsync(ApplicationDbContext context, int usuarioId)
    {
        if (!_configuration.GetValue("PublicSigning:Enabled", true))
            return new(false, "La firma pública está desactivada.");
        var token = _tokenService.Generar();
        string url;
        try { url = ConstruirUrlFirmaColaborador(_configuration["PublicSigning:BaseUrl"], token); }
        catch (ArgumentException excepcion) { return new(false, excepcion.Message); }
        var usuario = await context.Usuarios.FirstOrDefaultAsync(u => u.Id == usuarioId);
        if (usuario == null) return new(false, "Colaborador no encontrado.");
        if (!EmailService.EsEmailValido(usuario.Email)) return new(false, "El colaborador no tiene un email valido.");
        var original = await _pdfService.GenerarDocumentoColaboradorOriginalAsync(context, usuario);
        var now = DateTime.UtcNow;
        var solicitud = new SolicitudFirmaColaborador
        {
            UsuarioId = usuarioId, ProcesoId = Guid.NewGuid().ToString("D"), TokenHash = _tokenService.Hash(token),
            FechaCreacionUtc = now, FechaCaducidadUtc = now.AddDays(TokenExpirationDays),
            Estado = EstadoSolicitudFirma.Pendiente, EmailDestinatario = usuario.Email.Trim(),
            NombreDestinatario = string.Join(" ", new[] { usuario.Nombre, usuario.Apellidos }.Where(x => !string.IsNullOrWhiteSpace(x))),
            DocumentoOriginal = original, HashDocumentoOriginal = ContractSigningPdfService.CalcularHash(original)
        };
        context.SolicitudesFirmaColaboradores.Add(solicitud);
        await context.SaveChangesAsync();
        var email = await _emailService.EnviarEmailFirmaAsync(
            context,
            solicitud.EmailDestinatario,
            "Contrato de colaboración pendiente de firma",
            solicitud.NombreDestinatario ?? "colaborador",
            "Ponemos a tu disposición el contrato de colaboración mercantil para que puedas revisarlo y firmarlo de forma segura.",
            "Consultar y firmar contrato",
            url,
            solicitud.FechaCaducidadUtc);
        solicitud.Estado = email.exito ? EstadoSolicitudFirma.Enviado : EstadoSolicitudFirma.ErrorEnvio;
        if (email.exito)
        {
            var anteriores = await context.SolicitudesFirmaColaboradores
                .Where(s => s.UsuarioId == usuarioId && s.Id != solicitud.Id && s.Estado == EstadoSolicitudFirma.Enviado)
                .ToListAsync();
            foreach (var anterior in anteriores) anterior.Estado = EstadoSolicitudFirma.Cancelado;
        }
        else
        {
            _logger.LogWarning("No se pudo enviar la solicitud de firma {SolicitudId} de empresa {EmpresaId}: {Error}",
                solicitud.Id, context.EmpresaId, email.mensaje);
        }
        await context.SaveChangesAsync();
        return email.exito ? new(true, "Documentación enviada a firmar.", url) : new(false, email.mensaje);
    }

    public static string ConstruirUrlFirmaColaborador(string? baseUrl, string token)
    {
        if (!Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var direccion) ||
            (direccion.Scheme != Uri.UriSchemeHttps && !(direccion.Scheme == Uri.UriSchemeHttp && direccion.IsLoopback)) ||
            !string.IsNullOrEmpty(direccion.Query) || !string.IsNullOrEmpty(direccion.Fragment) || !string.IsNullOrEmpty(direccion.UserInfo))
            throw new ArgumentException("Configura PublicSigning:BaseUrl con una URL HTTPS pública válida para enviar contratos a firma.");
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("Token de firma no válido.");
        return $"{direccion.AbsoluteUri.TrimEnd('/')}/firma-colaborador/{Uri.EscapeDataString(token)}";
    }

    public async Task<SolicitudFirmaColaborador?> ObtenerSolicitudColaboradorAsync(string token)
    {
        if (!_configuration.GetValue("PublicSigning:Enabled", true)) return null;
        await using var context = await _dbContextProvider.CreateFirmaPublicaDbContextAsync<SolicitudFirmaColaborador>(token);
        if (context == null) return null;
        var solicitud = await context.SolicitudesFirmaColaboradores.FirstOrDefaultAsync(s => s.TokenHash == _tokenService.Hash(token));
        if (solicitud == null || solicitud.Estado is not (EstadoSolicitudFirma.Enviado or EstadoSolicitudFirma.Firmado)) return null;
        if (solicitud.FechaCaducidadUtc <= DateTime.UtcNow)
        {
            if (solicitud.Estado == EstadoSolicitudFirma.Enviado)
            {
                solicitud.Estado = EstadoSolicitudFirma.Caducado;
                await context.SaveChangesAsync();
            }
            return null;
        }
        if (string.IsNullOrWhiteSpace(solicitud.IpFirma))
        {
            var ipSolicitud = ObtenerIp();
            if (!string.IsNullOrWhiteSpace(ipSolicitud))
            {
                solicitud.IpFirma = ipSolicitud;
                await context.SaveChangesAsync();
            }
        }
        return solicitud;
    }

    public async Task<SolicitudFirmaColaborador?> ObtenerUltimaSolicitudColaboradorAsync(int usuarioId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        return await context.SolicitudesFirmaColaboradores.AsNoTracking()
            .Where(s => s.UsuarioId == usuarioId && s.Estado != EstadoSolicitudFirma.FirmadoManual)
            .OrderByDescending(s => s.Estado == EstadoSolicitudFirma.Firmado && s.DocumentoFirmado != null)
            .ThenByDescending(s => s.FechaCreacionUtc)
            .FirstOrDefaultAsync();
    }

    internal async Task<bool> TieneContratoColaboradorManualAsync(int usuarioId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        return context.EsSuperAdmin && await context.SolicitudesFirmaColaboradores.AnyAsync(s =>
            s.UsuarioId == usuarioId && s.Estado == EstadoSolicitudFirma.FirmadoManual && s.DocumentoFirmado != null);
    }

    public async Task<HashSet<int>> ObtenerUsuariosColaboradoresFirmadosAsync(IEnumerable<int> usuarioIds)
    {
        var ids = usuarioIds.Distinct().ToList();
        if (ids.Count == 0) return new HashSet<int>();
        await using var context = _dbContextProvider.CreateDbContext();
        var firmados = await context.SolicitudesFirmaColaboradores.AsNoTracking()
            .Where(s => ids.Contains(s.UsuarioId) && (s.Estado == EstadoSolicitudFirma.Firmado || s.Estado == EstadoSolicitudFirma.FirmadoManual) && s.DocumentoFirmado != null)
            .Select(s => s.UsuarioId)
            .Distinct()
            .ToListAsync();
        return firmados.ToHashSet();
    }

    internal async Task<(byte[]? Contenido, string? Nombre)> ObtenerDocumentoColaboradorFirmadoAsync(int usuarioId, bool manual)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        if (!context.EsSuperAdmin) return (null, null);
        var estado = manual ? EstadoSolicitudFirma.FirmadoManual : EstadoSolicitudFirma.Firmado;
        var contenido = await context.SolicitudesFirmaColaboradores.AsNoTracking()
            .Where(s => s.UsuarioId == usuarioId && s.Estado == estado && s.DocumentoFirmado != null)
            .OrderByDescending(s => s.FechaCreacionUtc)
            .Select(s => s.DocumentoFirmado)
            .FirstOrDefaultAsync();
        return contenido == null ? (null, null) : (contenido, manual ? "contrato-colaborador-firmado-manualmente.pdf" : "contrato-colaborador-firmado.pdf");
    }

    internal async Task<byte[]?> GenerarContratoColaboradorManualAsync(int usuarioId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        if (!context.EsSuperAdmin) return null;
        var usuario = await context.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == usuarioId);
        return usuario == null ? null : await _pdfService.GenerarDocumentoColaboradorOriginalAsync(context, usuario);
    }

    internal async Task<ResultadoFirma> GuardarContratoColaboradorManualAsync(int usuarioId, string nombre, byte[] contenido)
    {
        var error = ValidarPdfFirmaManual(nombre, contenido);
        if (error != null) return new(false, error);
        await using var context = _dbContextProvider.CreateDbContext();
        if (!context.EsSuperAdmin) return new(false, "Solo superadmin puede importar contratos firmados.");
        var usuario = await context.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == usuarioId);
        if (usuario == null) return new(false, "Usuario no encontrado en la empresa activa.");
        var now = DateTime.UtcNow;
        context.SolicitudesFirmaColaboradores.Add(new SolicitudFirmaColaborador
        {
            UsuarioId = usuarioId, ProcesoId = Guid.NewGuid().ToString("D"),
            TokenHash = _tokenService.Hash(_tokenService.Generar()), FechaCreacionUtc = now, FechaCaducidadUtc = now,
            Estado = EstadoSolicitudFirma.FirmadoManual, EmailDestinatario = usuario.Email,
            DocumentoFirmado = contenido, HashDocumentoFirmado = ContractSigningPdfService.CalcularHash(contenido)
        });
        await context.SaveChangesAsync();
        return new(true, "Contrato firmado manualmente guardado. La cuenta no se ha activado.");
    }

    public async Task<ResultadoFirma> CompletarFirmaColaboradorAsync(string token, byte[] firma, string? ipPublicaCliente = null)
    {
        if (!_configuration.GetValue("PublicSigning:Enabled", true)) return new(false, "La firma pública está desactivada.");
        if (firma.Length is 0 or > 2 * 1024 * 1024) return new(false, "La firma no es válida.");
        await using var context = await _dbContextProvider.CreateFirmaPublicaDbContextAsync<SolicitudFirmaColaborador>(token);
        if (context == null) return new(false, "El enlace no es válido.");
        var solicitud = await context.SolicitudesFirmaColaboradores.FirstOrDefaultAsync(s => s.TokenHash == _tokenService.Hash(token));
        if (solicitud == null || solicitud.Estado != EstadoSolicitudFirma.Enviado || solicitud.FechaCaducidadUtc <= DateTime.UtcNow) return new(false, "El enlace no es valido o ha caducado.");
        var usuario = await context.Usuarios.FirstOrDefaultAsync(u => u.Id == solicitud.UsuarioId);
        if (usuario == null) return new(false, "Colaborador no encontrado.");
        var ipFirma = ObtenerIp(ipPublicaCliente);
        if (string.IsNullOrWhiteSpace(ipFirma)) ipFirma = ObtenerIp(solicitud.IpFirma);
        var fechaFirmaUtc = DateTime.UtcNow;
        var firmado = await _pdfService.GenerarDocumentoColaboradorFirmadoAsync(context, usuario, firma, ipFirma, fechaFirmaUtc);
        solicitud.DocumentoFirmado = firmado; solicitud.FirmaImagen = firma; solicitud.Estado = EstadoSolicitudFirma.Firmado; solicitud.FechaFirmaUtc = fechaFirmaUtc; solicitud.HashDocumentoFirmado = ContractSigningPdfService.CalcularHash(firmado); solicitud.IpFirma = ipFirma; solicitud.UserAgentFirma = ObtenerUserAgent();
        await context.SaveChangesAsync();
        var email = await _emailService.EnviarContratoColaboradorFirmadoAsync(
            context, solicitud.EmailDestinatario, solicitud.NombreDestinatario ?? usuario.NombreUsuario, firmado);
        if (!email.exito)
        {
            _logger.LogWarning("No se pudo enviar el contrato firmado de la solicitud {SolicitudId} de empresa {EmpresaId}: {Error}",
                solicitud.Id, context.EmpresaId, email.mensaje);
            return new(true, "Contrato firmado correctamente, pero no se pudo enviar la copia por email. Contacta con superadmin para obtenerla.");
        }
        return new(true, "Contrato firmado correctamente. Hemos enviado una copia del PDF firmado a tu email para que puedas descargarla.");
    }

    public async Task<(byte[]? Contenido, string? Nombre)> ObtenerDocumentoPrivadoAsync(int contratoId, int documentoId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        var solicitud = await context.SolicitudesFirma.AsNoTracking()
            .Where(s => s.ContratoId == contratoId)
            .OrderByDescending(s => s.FechaCreacionUtc)
            .FirstOrDefaultAsync();
        if (solicitud == null || (documentoId != solicitud.DocumentoOriginalId && documentoId != solicitud.DocumentoFirmadoId))
        {
            return (null, null);
        }

        var documento = await context.FicherosContratos.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == documentoId && f.IdContrato == contratoId);
        return documento == null ? (null, null) : (documento.Fichero, documento.NombreFichero);
    }

    internal async Task<byte[]?> GenerarDocumentoFirmaManualAsync(int contratoId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        var contrato = await context.Contratos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == contratoId);
        if (contrato == null) return null;

        var cliente = contrato.IdCliente is int clienteId
            ? await context.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clienteId)
            : null;
        return await _pdfService.GenerarDocumentoOriginalAsync(context, contrato, cliente);
    }

    internal async Task<ResultadoFirma> GuardarDocumentoFirmaManualAsync(int contratoId, string nombre, byte[] contenido)
    {
        var error = ValidarPdfFirmaManual(nombre, contenido);
        if (error != null) return new(false, error);

        await using var context = _dbContextProvider.CreateDbContext();
        if (!await context.Contratos.AnyAsync(c => c.Id == contratoId))
            return new(false, "No se encontró el contrato en la empresa activa.");

        context.FicherosContratos.Add(new FicheroContrato
        {
            IdContrato = contratoId,
            TipoFichero = TipoDocumentoFirmaManual,
            NombreFichero = $"contrato-{contratoId}-firmado-manualmente-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}.pdf",
            Fichero = contenido
        });
        await context.SaveChangesAsync();
        return new(true, "PDF firmado manualmente guardado.");
    }

    private static string? ValidarPdfFirmaManual(string nombre, byte[] contenido) =>
        contenido.Length > MaxDocumentoFirmaManualBytes ? "El PDF firmado no debe superar los 10 MB."
        : !nombre.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || !contenido.AsSpan().StartsWith("%PDF-"u8)
            ? "Selecciona un archivo PDF válido." : null;

    private static IQueryable<FicheroContrato> DocumentosFirmaManual(ApplicationDbContext context, int contratoId) =>
        context.FicherosContratos.AsNoTracking()
            .Where(f => f.IdContrato == contratoId && f.TipoFichero == TipoDocumentoFirmaManual);

    internal async Task<List<(int Id, string? Nombre)>> ObtenerDocumentosFirmaManualAsync(int contratoId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        var documentos = await DocumentosFirmaManual(context, contratoId)
            .OrderByDescending(f => f.Id).Select(f => new { f.Id, f.NombreFichero }).ToListAsync();
        return documentos.Select(f => (f.Id, f.NombreFichero)).ToList();
    }

    internal async Task<FicheroContrato?> ObtenerDocumentoFirmaManualAsync(int contratoId, int documentoId)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        return await DocumentosFirmaManual(context, contratoId).FirstOrDefaultAsync(f => f.Id == documentoId);
    }

    private async Task<SolicitudFirma?> ObtenerSolicitudValidaAsync(ApplicationDbContext context, string token, bool sinSeguimiento = false)
    {
        var hash = _tokenService.Hash(token);
        var solicitud = await context.SolicitudesFirma.FirstOrDefaultAsync(s => s.TokenHash == hash);
        if (solicitud == null)
        {
            return null;
        }

        if (solicitud.FechaCaducidadUtc <= DateTime.UtcNow)
        {
            if (solicitud.Estado != EstadoSolicitudFirma.Firmado)
            {
                solicitud.Estado = EstadoSolicitudFirma.Caducado;
            }
            await RegistrarEventoAsync(solicitud.Id, "SolicitudCaducada", null, "OK", null, context);
            return null;
        }

        if (sinSeguimiento) context.Entry(solicitud).State = EntityState.Detached;
        return solicitud.Estado is EstadoSolicitudFirma.Enviado or EstadoSolicitudFirma.Pendiente or EstadoSolicitudFirma.EnProceso or EstadoSolicitudFirma.Firmado ? solicitud : null;
    }

    private async Task RegistrarEventoAsync(int solicitudId, string tipo, int? documentoId, string resultado, string? datos)
    {
        await using var context = _dbContextProvider.CreateDbContext();
        await RegistrarEventoAsync(solicitudId, tipo, documentoId, resultado, datos, context);
    }

    private async Task RegistrarEventoAsync(int solicitudId, string tipo, int? documentoId, string resultado, string? datos, ApplicationDbContext context)
    {
        context.SolicitudesFirmaEventos.Add(new SolicitudFirmaEvento
        {
            SolicitudFirmaId = solicitudId,
            TipoEvento = tipo,
            DocumentoId = documentoId,
            FechaHoraUtc = DateTime.UtcNow,
            Ip = ObtenerIp(),
            UserAgent = ObtenerUserAgent(),
            Resultado = resultado,
            Datos = datos
        });
        await context.SaveChangesAsync();
    }

    private string ConstruirUrl(string token)
    {
        var baseUrl = _configuration["PublicSigning:BaseUrl"]?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            var request = _httpContextAccessor.HttpContext?.Request;
            baseUrl = request == null ? string.Empty : $"{request.Scheme}://{request.Host}";
        }

        return $"{baseUrl}/firma/{Uri.EscapeDataString(token)}";
    }

    private string ObtenerIp(string? ipNavegador = null) =>
        FirmaIpResolver.ObtenerIpPublica(_httpContextAccessor.HttpContext, ipNavegador);

    private string ObtenerUserAgent()
    {
        return _httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString() ?? string.Empty;
    }

}