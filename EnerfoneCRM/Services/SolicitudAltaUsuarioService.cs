using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.RegularExpressions;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using Microsoft.EntityFrameworkCore;

namespace EnerfoneCRM.Services;

public sealed record DocumentoRegistro(string Nombre, byte[] Contenido);
public sealed record OpcionProveedor(int Id, string Nombre);
public sealed record DatosInvitacion(string Email, string Rol, string Empresa,
    List<OpcionProveedor> Comercializadoras, List<OpcionProveedor> Operadoras, List<OpcionProveedor> Alarmas);

public sealed class DatosRegistroInvitado
{
    [Required, StringLength(45)] public string NombreUsuario { get; set; } = "";
    [Required, StringLength(100)] public string Nombre { get; set; } = "";
    [Required, StringLength(100)] public string Apellidos { get; set; } = "";
    [Required, StringLength(20)] public string NifCif { get; set; } = "";
    [Required, StringLength(20)] public string Telefono { get; set; } = "";
    [Required, StringLength(255)] public string Direccion { get; set; } = "";
    [Required, StringLength(10)] public string CodigoPostal { get; set; } = "";
    [Required, StringLength(100)] public string Localidad { get; set; } = "";
    [Required] public string TipoEntidad { get; set; } = "";
    [StringLength(200)] public string? RazonSocialPyme { get; set; }
    [StringLength(20)] public string? CifPyme { get; set; }
    [Required, StringLength(34)] public string NumeroCuenta { get; set; } = "";
    [Required, StringLength(50, MinimumLength = 6)] public string Password { get; set; } = "";
    [Required, Compare(nameof(Password))] public string ConfirmarPassword { get; set; } = "";
    public string? TipoProveedor { get; set; }
    public int? ProveedorId { get; set; }
    public DocumentoRegistro? Dni { get; set; }
    public DocumentoRegistro? Cif { get; set; }
    public DocumentoRegistro? Poder { get; set; }
}

public class SolicitudAltaUsuarioService
{
    public static readonly string[] RolesPermitidos = ["Backoffice", "Director comercial", "Jefe de ventas", "Gestor", "Colaborador", "Proveedor"];
    private const int MaxDocumentoBytes = 5 * 1024 * 1024;
    private readonly DbContextProvider _provider;
    private readonly AuthService _auth;
    private readonly EmailService _email;
    private readonly FirmaService _firma;
    private readonly IConfiguration _config;
    private readonly ILogger<SolicitudAltaUsuarioService> _logger;
    private readonly FirmaTokenService _tokens = new();

    public SolicitudAltaUsuarioService(DbContextProvider provider, AuthService auth, EmailService email,
        FirmaService firma, IConfiguration config, ILogger<SolicitudAltaUsuarioService> logger)
    {
        _provider = provider;
        _auth = auth;
        _email = email;
        _firma = firma;
        _config = config;
        _logger = logger;
    }

    public async Task<(bool Exito, string Mensaje)> SolicitarAsync(string? email, string? rol)
    {
        email = email?.Trim().ToLowerInvariant();
        if (email is null || email.Length > 45 || !EmailService.EsEmailValido(email))
            return (false, "Introduce un email válido de hasta 45 caracteres.");
        if (!RolesPermitidos.Contains(rol, StringComparer.Ordinal))
            return (false, "Selecciona un rol válido.");
        if (!_auth.EstaAutenticado || !_auth.EsAdministrador || _auth.EsSuperAdmin || _auth.UsuarioActual == null)
            return (false, "Solo el administrador de la empresa puede solicitar usuarios.");

        var token = _tokens.Generar();
        string url;
        try { url = ConstruirUrlRegistro(_config["PublicSigning:BaseUrl"], token); }
        catch (ArgumentException ex) { return (false, ex.Message); }

        await using var context = _provider.CreateDbContext();
        var adminId = _auth.UsuarioActual.Id;
        if (context.EsSuperAdmin || context.EmpresaId <= 0 ||
            !await context.Usuarios.AnyAsync(u => u.Id == adminId && u.Activo && u.Rol == "Administrador"))
            return (false, "Solo el administrador activo de la empresa puede solicitar usuarios.");
        if (await context.Usuarios.AnyAsync(u => u.Email == email))
            return (false, "Ya existe un usuario con este email en la empresa.");

        var ahora = DateTime.UtcNow;
        var solicitud = await context.SolicitudesAltaUsuario.SingleOrDefaultAsync(s => s.Email == email);
        if (solicitud != null && solicitud.FechaCompletadaUtc == null && solicitud.FechaCaducidadUtc > ahora)
            return (false, "Ya existe una invitación vigente para este email.");
        if (solicitud == null)
        {
            solicitud = new SolicitudAltaUsuario { Email = email };
            context.SolicitudesAltaUsuario.Add(solicitud);
        }
        solicitud.Rol = rol!;
        solicitud.TokenHash = _tokens.Hash(token);
        solicitud.FechaCreacionUtc = ahora;
        solicitud.FechaCaducidadUtc = ahora.AddDays(7);
        solicitud.FechaCompletadaUtc = null;
        try { await context.SaveChangesAsync(); }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "No se pudo guardar una invitación de empresa {EmpresaId}", context.EmpresaId);
            return (false, "No se pudo guardar la solicitud. Comprueba si ya existe una invitación para este email.");
        }

        var enviado = await _email.EnviarEmailFirmaAsync(context, email, "Completa tu registro",
            email, "Se ha solicitado tu incorporación. Completa el formulario para registrar tu cuenta.",
            "Completar registro", url, solicitud.FechaCaducidadUtc);
        if (!enviado.exito)
        {
            context.SolicitudesAltaUsuario.Remove(solicitud);
            await context.SaveChangesAsync();
            return (false, $"No se ha enviado la invitación: {enviado.mensaje}");
        }

        try
        {
            await using var auth = _provider.CreateAuthenticationDbContext();
            var superadmin = await auth.PerfilesSuperAdmin.Where(p => p.Id == 1).Select(p => p.Email).SingleOrDefaultAsync();
            var empresa = await auth.Empresas.Where(e => e.Id == context.EmpresaId).Select(e => e.Nombre).SingleOrDefaultAsync();
            if (!EmailService.EsEmailValido(superadmin) || string.IsNullOrWhiteSpace(empresa))
                return (true, "Invitación enviada, pero no se pudo notificar a superadmin: revisa su email y la empresa.");
            var cuerpo = $"<p>La empresa <strong>{WebUtility.HtmlEncode(empresa)}</strong> ha solicitado un usuario.</p>" +
                $"<p><strong>Email:</strong> {WebUtility.HtmlEncode(email)}<br><strong>Rol:</strong> {WebUtility.HtmlEncode(rol)}</p>";
            var aviso = await _email.EnviarEmailSimpleAsync(context, superadmin!, "Solicitud de alta de usuario", cuerpo);
            return aviso.exito
                ? (true, "Invitación enviada y superadmin notificado.")
                : (true, $"Invitación enviada, pero no se pudo notificar a superadmin: {aviso.mensaje}");
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException)
        {
            _logger.LogError(ex, "No se pudo notificar a superadmin sobre una invitación de empresa {EmpresaId}", context.EmpresaId);
            return (true, "Invitación enviada, pero no se pudo notificar a superadmin. Revisa la conexión y su perfil.");
        }
    }

    public async Task<DatosInvitacion?> ObtenerInvitacionAsync(string token)
    {
        await using var context = await _provider.CreateRegistroInvitadoDbContextAsync(token);
        if (context == null) return null;
        var hash = _tokens.Hash(token);
        var ahora = DateTime.UtcNow;
        var solicitud = await context.SolicitudesAltaUsuario.AsNoTracking().SingleOrDefaultAsync(s =>
            s.TokenHash == hash && s.FechaCompletadaUtc == null && s.FechaCaducidadUtc > ahora);
        if (solicitud == null || !RolesPermitidos.Contains(solicitud.Rol, StringComparer.Ordinal)) return null;
        await using var auth = _provider.CreateAuthenticationDbContext();
        var empresa = await auth.Empresas.Where(e => e.Id == context.EmpresaId).Select(e => e.Nombre).SingleAsync();
        var comercializadoras = new List<OpcionProveedor>();
        var operadoras = new List<OpcionProveedor>();
        var alarmas = new List<OpcionProveedor>();
        if (solicitud.Rol == "Proveedor")
        {
            comercializadoras = await context.Comercializadoras.Where(p => p.Activo).OrderBy(p => p.Nombre)
                .Select(p => new OpcionProveedor(p.Id, p.Nombre)).ToListAsync();
            operadoras = await context.Operadoras.Where(p => p.Activo).OrderBy(p => p.Nombre)
                .Select(p => new OpcionProveedor(p.Id, p.Nombre)).ToListAsync();
            alarmas = await context.EmpresasAlarmas.Where(p => p.Activo).OrderBy(p => p.Nombre)
                .Select(p => new OpcionProveedor(p.Id, p.Nombre)).ToListAsync();
        }
        return new DatosInvitacion(solicitud.Email, solicitud.Rol, empresa, comercializadoras, operadoras, alarmas);
    }

    public async Task<(bool Exito, string Mensaje)> CompletarAsync(string token, DatosRegistroInvitado datos)
    {
        var error = Validar(datos);
        if (error != null) return (false, error);
        await using var context = await _provider.CreateRegistroInvitadoDbContextAsync(token);
        if (context == null) return (false, "La invitación no es válida, ha caducado o ya se ha utilizado.");
        var ahora = DateTime.UtcNow;
        var hash = _tokens.Hash(token);
        var solicitud = await context.SolicitudesAltaUsuario.SingleOrDefaultAsync(s =>
            s.TokenHash == hash && s.FechaCompletadaUtc == null && s.FechaCaducidadUtc > ahora);
        if (solicitud == null || !RolesPermitidos.Contains(solicitud.Rol, StringComparer.Ordinal))
            return (false, "La invitación no es válida, ha caducado o ya se ha utilizado.");
        await using var auth = _provider.CreateAuthenticationDbContext();
        if (await auth.Usuarios.AnyAsync(u => u.NombreUsuario == datos.NombreUsuario.Trim()))
            return (false, "Ya existe un usuario con ese nombre.");
        if (await context.Usuarios.AnyAsync(u => u.Email == solicitud.Email))
            return (false, "Ya existe un usuario con ese email en la empresa.");

        string? comercializadora = null;
        if (solicitud.Rol == "Proveedor")
        {
            if (datos.ProveedorId is not > 0) return (false, "Selecciona un proveedor.");
            var valido = datos.TipoProveedor switch
            {
                "energia" => await context.Comercializadoras.AnyAsync(p => p.Id == datos.ProveedorId && p.Activo),
                "telefonia" => await context.Operadoras.AnyAsync(p => p.Id == datos.ProveedorId && p.Activo),
                "alarmas" => await context.EmpresasAlarmas.AnyAsync(p => p.Id == datos.ProveedorId && p.Activo),
                _ => false
            };
            if (!valido) return (false, "El proveedor seleccionado no está disponible en esta empresa.");
            if (datos.TipoProveedor == "energia")
                comercializadora = await context.Comercializadoras.Where(p => p.Id == datos.ProveedorId).Select(p => p.Nombre).SingleAsync();
        }

        var archivos = new List<string>();
        var guardado = false;
        try
        {
            var usuario = new Usuario
            {
                NombreUsuario = datos.NombreUsuario.Trim(), Email = solicitud.Email, Rol = solicitud.Rol, Activo = false,
                PasswordHash = datos.Password, Nombre = datos.Nombre.Trim(), Apellidos = datos.Apellidos.Trim(),
                NifCif = DocumentoIdentidad.Normalizar(datos.NifCif), Telefono = datos.Telefono.Trim(),
                Direccion = datos.Direccion.Trim(), CodigoPostal = datos.CodigoPostal.Trim(), Localidad = datos.Localidad.Trim(),
                TipoEntidad = datos.TipoEntidad, NumeroCuenta = NormalizarIban(datos.NumeroCuenta),
                RazonSocialPyme = Usuario.EsPyme(datos.TipoEntidad) ? datos.RazonSocialPyme?.Trim() : null,
                CifPyme = Usuario.EsPyme(datos.TipoEntidad) ? DocumentoIdentidad.Normalizar(datos.CifPyme) : null,
                Comercializadora = comercializadora
            };
            if (datos.Dni != null && datos.TipoEntidad == Usuario.TipoAutonomo)
                usuario.ArchivoDni = await GuardarDocumentoAsync(context.EmpresaId, datos.Dni, archivos);
            if (datos.Cif != null && Usuario.EsPyme(datos.TipoEntidad))
                usuario.ArchivoCif = await GuardarDocumentoAsync(context.EmpresaId, datos.Cif, archivos);
            if (datos.Poder != null && Usuario.EsPyme(datos.TipoEntidad))
                usuario.ArchivoPoder = await GuardarDocumentoAsync(context.EmpresaId, datos.Poder, archivos);

            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                solicitud.FechaCompletadaUtc = DateTime.UtcNow;
                context.Usuarios.Add(usuario);
                await context.SaveChangesAsync();
                if (solicitud.Rol == "Proveedor")
                {
                    var proveedorId = datos.ProveedorId!.Value;
                    if (datos.TipoProveedor == "energia") context.UsuarioComercializadoras.Add(new UsuarioComercializadora { UsuarioId = usuario.Id, ComercializadoraId = proveedorId });
                    if (datos.TipoProveedor == "telefonia") context.UsuarioOperadoras.Add(new UsuarioOperadora { UsuarioId = usuario.Id, OperadoraId = proveedorId });
                    if (datos.TipoProveedor == "alarmas") context.UsuarioEmpresasAlarmas.Add(new UsuarioEmpresaAlarma { UsuarioId = usuario.Id, EmpresaAlarmaId = proveedorId });
                    await context.SaveChangesAsync();
                }
                await transaction.CommitAsync();
                guardado = true;
            }
            try
            {
                var firma = await _firma.CrearSolicitudColaboradorAsync(context, usuario.Id);
                if (!firma.Exito)
                    return (true, $"Cuenta creada. No se pudo enviar el contrato: {firma.Mensaje} Contacta con superadmin para reenviarlo.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo enviar el contrato del usuario {UsuarioId}", usuario.Id);
                return (true, "Cuenta creada, pero no se pudo enviar el contrato. Contacta con superadmin para reenviarlo.");
            }
            return (true, "Cuenta creada. Revisa tu email para firmar el contrato. Superadmin deberá activar la cuenta.");
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "La invitación ya se ha utilizado o modificado");
            return (false, "La invitación ya se ha utilizado o modificado.");
        }
        catch (Exception ex) when (ex is DbUpdateException or IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "No se pudo completar el registro de empresa {EmpresaId}", context.EmpresaId);
            if (guardado)
                return (true, "La cuenta se ha creado, pero no se pudo enviar el contrato. Contacta con superadmin para reenviarlo.");
            return (false, "No se pudo completar el registro. Comprueba los datos e inténtalo de nuevo.");
        }
        finally
        {
            if (!guardado)
                foreach (var archivo in archivos)
                    try { File.Delete(archivo); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { _logger.LogWarning(ex, "No se pudo eliminar un documento de registro"); }
        }
    }

    internal static string? Validar(DatosRegistroInvitado datos)
    {
        var errores = new List<ValidationResult>();
        if (!Validator.TryValidateObject(datos, new ValidationContext(datos), errores, true))
            return errores[0].ErrorMessage ?? "Revisa los campos obligatorios.";
        if (datos.NombreUsuario.Trim().Equals("superadmin", StringComparison.OrdinalIgnoreCase))
            return "El nombre de usuario está reservado.";
        var nif = DocumentoIdentidad.Normalizar(datos.NifCif);
        if (!DocumentoIdentidad.EsValido(nif, "DNI") && !DocumentoIdentidad.EsValido(nif, "NIE"))
            return "Introduce un DNI o NIE válido.";
        if (!Regex.IsMatch(datos.Telefono.Trim(), @"^\+?[0-9 ]+$") || datos.Telefono.Count(char.IsDigit) is < 9 or > 15)
            return "Introduce un teléfono válido.";
        if (!Regex.IsMatch(datos.CodigoPostal.Trim(), @"^\d{5}$"))
            return "El código postal debe contener cinco dígitos.";
        if (datos.TipoEntidad is not (Usuario.TipoAutonomo or Usuario.TipoPyme))
            return "Selecciona un tipo de entidad válido.";
        var tipoError = Usuario.ValidarTipoEntidad(datos.TipoEntidad, datos.RazonSocialPyme, datos.CifPyme);
        if (tipoError != null) return tipoError;
        if (Usuario.EsPyme(datos.TipoEntidad) && !DocumentoIdentidad.EsValido(datos.CifPyme, "CIF"))
            return "Introduce un CIF de empresa válido.";
        if (!EsIbanValido(datos.NumeroCuenta)) return "Introduce un IBAN válido.";
        if (datos.TipoEntidad == Usuario.TipoAutonomo && !DocumentoValido(datos.Dni))
            return "Adjunta el DNI en PDF, JPG o PNG, de hasta 5 MB.";
        if (Usuario.EsPyme(datos.TipoEntidad) && (!DocumentoValido(datos.Cif) || !DocumentoValido(datos.Poder)))
            return "Adjunta el CIF y el poder en PDF, JPG o PNG, de hasta 5 MB cada uno.";
        return null;
    }

    internal static bool EsIbanValido(string valor)
    {
        var iban = NormalizarIban(valor);
        if (!Regex.IsMatch(iban, @"^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$") ||
            (iban.StartsWith("ES", StringComparison.Ordinal) && iban.Length != 24)) return false;
        var resto = 0;
        foreach (var c in iban[4..] + iban[..4])
        {
            var digitos = c is >= 'A' and <= 'Z' ? (c - 'A' + 10).ToString() : c.ToString();
            foreach (var d in digitos) resto = (resto * 10 + d - '0') % 97;
        }
        return resto == 1;
    }

    private static string NormalizarIban(string valor) => string.Concat(valor.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

    private static bool DocumentoValido(DocumentoRegistro? documento)
    {
        if (documento == null || documento.Contenido.Length is 0 or > MaxDocumentoBytes) return false;
        var bytes = documento.Contenido;
        return Path.GetExtension(documento.Nombre).ToLowerInvariant() switch
        {
            ".pdf" => bytes.AsSpan().StartsWith("%PDF-"u8),
            ".jpg" or ".jpeg" => bytes.AsSpan().StartsWith(new byte[] { 0xff, 0xd8, 0xff }),
            ".png" => bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }),
            _ => false
        };
    }

    private async Task<string> GuardarDocumentoAsync(int empresaId, DocumentoRegistro documento, List<string> archivos)
    {
        var raiz = _config.GetValue<string>("StoragePath");
        if (string.IsNullOrEmpty(raiz)) raiz = Path.Combine(Directory.GetCurrentDirectory(), "storage");
        var relativo = empresaId == _config.GetValue("Empresas:EmpresaDatosExistentesId", 1)
            ? "usuarios" : $"empresas/{empresaId}/usuarios";
        var nombre = $"{Guid.NewGuid():N}{Path.GetExtension(documento.Nombre).ToLowerInvariant()}";
        var directorio = Path.Combine(raiz, relativo);
        Directory.CreateDirectory(directorio);
        var ruta = Path.Combine(directorio, nombre);
        archivos.Add(ruta);
        await File.WriteAllBytesAsync(ruta, documento.Contenido);
        return $"{relativo}/{nombre}";
    }

    internal static string ConstruirUrlRegistro(string? baseUrl, string token)
    {
        if (!Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var direccion) ||
            (direccion.Scheme != Uri.UriSchemeHttps && !(direccion.Scheme == Uri.UriSchemeHttp && direccion.IsLoopback)) ||
            !string.IsNullOrEmpty(direccion.Query) || !string.IsNullOrEmpty(direccion.Fragment) || !string.IsNullOrEmpty(direccion.UserInfo))
            throw new ArgumentException("Configura PublicSigning:BaseUrl con una URL HTTPS pública válida.");
        return $"{direccion.AbsoluteUri.TrimEnd('/')}/registro-invitado/{Uri.EscapeDataString(token)}";
    }
}
