using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using EnerfoneCRM.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EnerfoneCRM.Tests;

public class SolicitudAltaUsuarioTests
{
    private static DatosRegistroInvitado DatosValidos() => new()
    {
        NombreUsuario = "invitado", Nombre = "Ana", Apellidos = "Pérez",
        NifCif = "12345678Z", Telefono = "+34612345678", Direccion = "Calle 1",
        CodigoPostal = "28001", Localidad = "Madrid", TipoEntidad = Usuario.TipoAutonomo,
        NumeroCuenta = "ES91 2100 0418 4502 0005 1332", Password = "secreto123", ConfirmarPassword = "secreto123",
        Dni = new DocumentoRegistro("dni.pdf", "%PDF-1.4"u8.ToArray())
    };

    [Fact]
    public void RegistroRequiereDatosValidosYDocumentosSegunTipo()
    {
        var datos = DatosValidos();
        Assert.Null(SolicitudAltaUsuarioService.Validar(datos));
        datos.NumeroCuenta = "ES0021000418450200051332";
        Assert.Contains("IBAN", SolicitudAltaUsuarioService.Validar(datos)!);
        datos.NumeroCuenta = "ES9121000418450200051332";
        datos.Dni = new DocumentoRegistro("dni.pdf", new byte[] { 1, 2, 3 });
        Assert.Contains("DNI", SolicitudAltaUsuarioService.Validar(datos)!);
        datos.TipoEntidad = "Autónomo";
        Assert.Contains("tipo", SolicitudAltaUsuarioService.Validar(datos)!);
        datos.TipoEntidad = Usuario.TipoPyme;
        datos.RazonSocialPyme = "Empresa";
        datos.CifPyme = "B99286320";
        Assert.Contains("CIF", SolicitudAltaUsuarioService.Validar(datos)!);
    }

    [Theory]
    [InlineData("https://crm.example.com/base", true)]
    [InlineData("http://localhost:5170", true)]
    [InlineData("http://crm.example.com", false)]
    [InlineData("https://crm.example.com/?x=1", false)]
    public void EnlaceSoloUsaBasePublicaSegura(string url, bool valido)
    {
        if (valido)
            Assert.EndsWith("/registro-invitado/token", SolicitudAltaUsuarioService.ConstruirUrlRegistro(url, "token"));
        else
            Assert.Throws<ArgumentException>(() => SolicitudAltaUsuarioService.ConstruirUrlRegistro(url, "token"));
    }

    [Fact]
    public async Task RegistroUsaEmpresaYRolDelTokenYNoPermiteReutilizarlo()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
        using (var admin = new ApplicationDbContext(options, 1, true))
        {
            admin.Empresas.AddRange(new Empresa { Id = 1, Nombre = "A" }, new Empresa { Id = 2, Nombre = "B" });
            admin.SaveChanges();
        }
        var token = new FirmaTokenService().Generar();
        using (var empresa = new ApplicationDbContext(options, 2))
        {
            empresa.SolicitudesAltaUsuario.Add(new SolicitudAltaUsuario
            {
                Email = "invitado@example.com", Rol = "Colaborador", TokenHash = new FirmaTokenService().Hash(token),
                FechaCreacionUtc = DateTime.UtcNow, FechaCaducidadUtc = DateTime.UtcNow.AddDays(1)
            });
            empresa.SaveChanges();
        }

        var storage = Path.Combine(Path.GetTempPath(), "enerfone-registro-" + Guid.NewGuid().ToString("N"));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
        {
            ["StoragePath"] = storage,
            ["PublicSigning:Enabled"] = "false"
        }).Build();
        var sesion = new EmpresaContext();
        sesion.Establecer(1);
        var http = new HttpContextAccessor();
        var provider = new ProviderEnMemoria(options, config, http, sesion);
        var email = new EmailService(provider);
        var firma = new FirmaService(provider, email, new ContractSigningPdfService(provider), config, http, NullLogger<FirmaService>.Instance);
        var service = new SolicitudAltaUsuarioService(provider, null!, email, firma, config, NullLogger<SolicitudAltaUsuarioService>.Instance);
        string? archivo = null;
        try
        {
            var invitacion = await service.ObtenerInvitacionAsync(token);
            Assert.NotNull(invitacion);
            Assert.Equal("B", invitacion.Empresa);
            var resultado = await service.CompletarAsync(token, DatosValidos());
            Assert.True(resultado.Exito, resultado.Mensaje);
            Assert.Contains("contrato", resultado.Mensaje);
            Assert.Null(await service.ObtenerInvitacionAsync(token));
            Assert.False((await service.CompletarAsync(token, DatosValidos())).Exito);
            Assert.Equal(1, sesion.EmpresaId);

            using var empresa1 = new ApplicationDbContext(options, 1);
            using var empresa2 = new ApplicationDbContext(options, 2);
            Assert.Empty(empresa1.Usuarios);
            var usuario = Assert.Single(empresa2.Usuarios);
            Assert.Equal("invitado@example.com", usuario.Email);
            Assert.Equal("Colaborador", usuario.Rol);
            Assert.False(usuario.Activo);
            Assert.NotNull(Assert.Single(empresa2.SolicitudesAltaUsuario).FechaCompletadaUtc);
            archivo = Path.Combine(storage, usuario.ArchivoDni!);
            Assert.True(File.Exists(archivo));
        }
        finally
        {
            if (archivo != null && File.Exists(archivo)) File.Delete(archivo);
            var usuarios = Path.Combine(storage, "empresas", "2", "usuarios");
            if (Directory.Exists(usuarios)) Directory.Delete(usuarios);
            var empresa = Path.Combine(storage, "empresas", "2");
            if (Directory.Exists(empresa)) Directory.Delete(empresa);
            var empresas = Path.Combine(storage, "empresas");
            if (Directory.Exists(empresas)) Directory.Delete(empresas);
            if (Directory.Exists(storage)) Directory.Delete(storage);
        }
    }

    [Fact]
    public async Task TokenCaducadoOEmpresaInactivaNoResuelveEmpresa()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var admin = new ApplicationDbContext(options, 1, true))
        {
            admin.Empresas.AddRange(new Empresa { Id = 1, Nombre = "A" }, new Empresa { Id = 2, Nombre = "B", Activa = false });
            admin.SaveChanges();
        }
        var tokens = new FirmaTokenService();
        using (var primera = new ApplicationDbContext(options, 1))
        {
            primera.SolicitudesAltaUsuario.Add(new SolicitudAltaUsuario
            {
                Email = "a@example.com", Rol = "Gestor", TokenHash = tokens.Hash("caducado"),
                FechaCaducidadUtc = DateTime.UtcNow.AddMinutes(-1)
            });
            primera.SaveChanges();
        }
        using (var segunda = new ApplicationDbContext(options, 2))
        {
            segunda.SolicitudesAltaUsuario.Add(new SolicitudAltaUsuario
            {
                Email = "b@example.com", Rol = "Gestor", TokenHash = tokens.Hash("inactiva"),
                FechaCaducidadUtc = DateTime.UtcNow.AddDays(1)
            });
            segunda.SaveChanges();
        }
        var provider = new ProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), new EmpresaContext());
        Assert.Null(await provider.CreateRegistroInvitadoDbContextAsync("caducado"));
        Assert.Null(await provider.CreateRegistroInvitadoDbContextAsync("inactiva"));
        Assert.Null(await provider.CreateRegistroInvitadoDbContextAsync("desconocido"));
    }

    [Fact]
    public async Task ProveedorDebePertenecerALaEmpresaDeLaInvitacion()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var admin = new ApplicationDbContext(options, 1, true))
        {
            admin.Empresas.AddRange(new Empresa { Id = 1, Nombre = "A" }, new Empresa { Id = 2, Nombre = "B" });
            admin.Comercializadoras.Add(new Comercializadora { Id = 10, Nombre = "Proveedor A" });
            admin.SaveChanges();
        }
        var tokens = new FirmaTokenService();
        using (var empresa = new ApplicationDbContext(options, 2))
        {
            empresa.SolicitudesAltaUsuario.Add(new SolicitudAltaUsuario
            {
                Email = "proveedor@example.com", Rol = "Proveedor", TokenHash = tokens.Hash("token"),
                FechaCaducidadUtc = DateTime.UtcNow.AddDays(1)
            });
            empresa.SaveChanges();
        }
        var config = new ConfigurationBuilder().Build();
        var http = new HttpContextAccessor();
        var provider = new ProviderEnMemoria(options, config, http, new EmpresaContext());
        var email = new EmailService(provider);
        var firma = new FirmaService(provider, email, new ContractSigningPdfService(provider), config, http, NullLogger<FirmaService>.Instance);
        var service = new SolicitudAltaUsuarioService(provider, null!, email, firma, config, NullLogger<SolicitudAltaUsuarioService>.Instance);
        var datos = DatosValidos();
        datos.TipoProveedor = "energia";
        datos.ProveedorId = 10;

        var invitacion = await service.ObtenerInvitacionAsync("token");
        Assert.NotNull(invitacion);
        Assert.Empty(invitacion.Comercializadoras);
        var resultado = await service.CompletarAsync("token", datos);
        Assert.False(resultado.Exito);
        Assert.Contains("proveedor", resultado.Mensaje);
        using var segunda = new ApplicationDbContext(options, 2);
        Assert.Empty(segunda.Usuarios);
        Assert.Null(Assert.Single(segunda.SolicitudesAltaUsuario).FechaCompletadaUtc);
    }

    [Fact]
    public async Task SolicitudInvalidaONoEnviadaNoCreaUsuarioNiDejaInvitacion()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var admin = new ApplicationDbContext(options, 1, true))
        {
            admin.Empresas.Add(new Empresa { Id = 1, Nombre = "A" });
            admin.Usuarios.Add(new Usuario
            {
                Id = 10, NombreUsuario = "admin", Rol = "Administrador", Activo = true,
                PasswordHash = "password", ExcluirLogAcceso = true
            });
            admin.SaveChanges();
        }
        var config = new ConfigurationBuilder().AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
        {
            ["PublicSigning:BaseUrl"] = "https://crm.example.com"
        }).Build();
        var empresa = new EmpresaContext();
        var http = new HttpContextAccessor();
        var provider = new ProviderEnMemoria(options, config, http, empresa);
        var auth = new AuthService(provider, null!, null!, null!, empresa, new EphemeralDataProtectionProvider(), null!);
        Assert.True((await auth.Login("admin", "password")).exito);
        var email = new EmailService(provider);
        var firma = new FirmaService(provider, email, new ContractSigningPdfService(provider), config, http, NullLogger<FirmaService>.Instance);
        var service = new SolicitudAltaUsuarioService(provider, auth, email, firma, config, NullLogger<SolicitudAltaUsuarioService>.Instance);

        Assert.False((await service.SolicitarAsync("mal", "Gestor")).Exito);
        Assert.False((await service.SolicitarAsync("nuevo@example.com", "Administrador")).Exito);
        Assert.False((await service.SolicitarAsync("nuevo@example.com", "Gestor")).Exito);
        using var verificacion = new ApplicationDbContext(options, 1);
        Assert.Empty(verificacion.SolicitudesAltaUsuario);
        Assert.Single(verificacion.Usuarios);
    }

    [Fact]
    public async Task SolicitudEnviaAvisosYUsuarioRecibeContratoTrasRegistroYFirma()
    {
        var servidor = new TcpListener(IPAddress.Loopback, 0);
        servidor.Start();
        using var cancelacion = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var recibidos = RecibirCorreosAsync(servidor, 4, cancelacion.Token);
        var storage = Path.Combine(Path.GetTempPath(), "enerfone-correo-" + Guid.NewGuid().ToString("N"));
        string? archivo = null;
        try
        {
            var puerto = ((IPEndPoint)servidor.LocalEndpoint).Port;
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
            using (var admin = new ApplicationDbContext(options, 1, true))
            {
                admin.Empresas.Add(new Empresa { Id = 1, Nombre = "Empresa de prueba" });
                admin.PerfilesSuperAdmin.Add(new PerfilSuperAdmin { Email = "super@example.com" });
                admin.Usuarios.Add(new Usuario
                {
                    Id = 10, NombreUsuario = "admin", Rol = "Administrador", Activo = true,
                    PasswordHash = "password", ExcluirLogAcceso = true
                });
                admin.ConfiguracionesEmpresa.Add(new ConfiguracionEmpresa
                {
                    NombreEmpresa = "Empresa de prueba", SmtpServidor = "127.0.0.1", SmtpPuerto = puerto,
                    SmtpUsuario = "test", SmtpPassword = "test", SmtpEmailDesde = "crm@example.com", SmtpUsarSsl = false
                });
                admin.SaveChanges();
            }
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["StoragePath"] = storage,
                ["PublicSigning:BaseUrl"] = "https://crm.example.com"
            }).Build();
            var empresa = new EmpresaContext();
            var http = new HttpContextAccessor();
            var provider = new ProviderEnMemoria(options, config, http, empresa);
            var auth = new AuthService(provider, null!, null!, null!, empresa, new EphemeralDataProtectionProvider(), null!);
            Assert.True((await auth.Login("admin", "password")).exito);
            var email = new EmailService(provider);
            var firma = new FirmaService(provider, email, new ContractSigningPdfService(provider), config, http, NullLogger<FirmaService>.Instance);
            var service = new SolicitudAltaUsuarioService(provider, auth, email, firma, config, NullLogger<SolicitudAltaUsuarioService>.Instance);

            var solicitud = await service.SolicitarAsync("nuevo@example.com", "Gestor");
            Assert.True(solicitud.Exito, solicitud.Mensaje);
            Assert.Equal(2, recibidos.Resultado.Count);
            var cuerpo = DecodificarCuerpo(recibidos.Resultado[0].Mensaje);
            var enlace = Regex.Match(cuerpo, @"https://crm\.example\.com/registro-invitado/([A-Za-z0-9_-]+)");
            Assert.True(enlace.Success, cuerpo);
            Assert.Contains("nuevo@example.com", recibidos.Resultado[0].Destinatario);
            Assert.Contains("super@example.com", recibidos.Resultado[1].Destinatario);
            var token = enlace.Groups[1].Value;
            var resultado = await service.CompletarAsync(token, DatosValidos());
            Assert.True(resultado.Exito, resultado.Mensaje);
            Assert.DoesNotContain("No se pudo", resultado.Mensaje);
            Assert.Contains("nuevo@example.com", recibidos.Resultado[2].Destinatario);
            var enlaceFirma = Regex.Match(DecodificarCuerpo(recibidos.Resultado[2].Mensaje),
                @"https://crm\.example\.com/firma-colaborador/([A-Za-z0-9_-]+)");
            Assert.True(enlaceFirma.Success);
            empresa.Establecer(0);
            var imagenFirma = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jR5sAAAAASUVORK5CYII=");
            var firmada = await firma.CompletarFirmaColaboradorAsync(enlaceFirma.Groups[1].Value, imagenFirma);
            Assert.True(firmada.Exito, firmada.Mensaje);
            Assert.Contains("Hemos enviado", firmada.Mensaje);
            await recibidos.Tarea;
            Assert.Contains("nuevo@example.com", recibidos.Resultado[3].Destinatario);
            Assert.Contains("contrato-colaboracion-firmado.pdf", recibidos.Resultado[3].Mensaje);
            Assert.Contains("application/pdf", recibidos.Resultado[3].Mensaje);
            using var verificacion = new ApplicationDbContext(options, 1);
            var usuario = verificacion.Usuarios.Single(u => u.NombreUsuario == "invitado");
            Assert.Equal("Gestor", usuario.Rol);
            var contratoFirmado = Assert.Single(verificacion.SolicitudesFirmaColaboradores);
            Assert.Equal(EstadoSolicitudFirma.Firmado, contratoFirmado.Estado);
            Assert.NotNull(contratoFirmado.DocumentoFirmado);
            Assert.Contains(Convert.ToBase64String(contratoFirmado.DocumentoFirmado),
                Regex.Replace(recibidos.Resultado[3].Mensaje, @"\s", ""));
            Assert.False((await firma.CompletarFirmaColaboradorAsync(enlaceFirma.Groups[1].Value, imagenFirma)).Exito);
            Assert.Equal(4, recibidos.Resultado.Count);
            archivo = Path.Combine(storage, usuario.ArchivoDni!);
        }
        finally
        {
            cancelacion.Cancel();
            servidor.Stop();
            if (archivo != null && File.Exists(archivo)) File.Delete(archivo);
            var usuarios = Path.Combine(storage, "usuarios");
            if (Directory.Exists(usuarios)) Directory.Delete(usuarios);
            if (Directory.Exists(storage)) Directory.Delete(storage);
        }
    }

    private static (Task Tarea, List<(string Destinatario, string Mensaje)> Resultado) RecibirCorreosAsync(
        TcpListener servidor, int cantidad, CancellationToken cancellationToken)
    {
        var resultado = new List<(string Destinatario, string Mensaje)>();
        var tarea = Task.Run(async () =>
        {
            for (var i = 0; i < cantidad; i++)
            {
                using var cliente = await servidor.AcceptTcpClientAsync(cancellationToken);
                await using var stream = cliente.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                await using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true) { NewLine = "\r\n", AutoFlush = true };
                await writer.WriteLineAsync("220 localhost ESMTP");
                var destinatario = "";
                string? linea;
                while ((linea = await reader.ReadLineAsync(cancellationToken)) != null)
                {
                    if (linea.StartsWith("RCPT TO:", StringComparison.OrdinalIgnoreCase)) destinatario = linea;
                    if (linea.Equals("DATA", StringComparison.OrdinalIgnoreCase))
                    {
                        await writer.WriteLineAsync("354 End with dot");
                        var mensaje = new StringBuilder();
                        while ((linea = await reader.ReadLineAsync(cancellationToken)) != null && linea != ".")
                            mensaje.AppendLine(linea);
                        resultado.Add((destinatario, mensaje.ToString()));
                        await writer.WriteLineAsync("250 OK");
                    }
                    else if (linea.Equals("QUIT", StringComparison.OrdinalIgnoreCase))
                    {
                        await writer.WriteLineAsync("221 Bye");
                        break;
                    }
                    else await writer.WriteLineAsync("250 OK");
                }
            }
        }, cancellationToken);
        return (tarea, resultado);
    }

    private static string DecodificarCuerpo(string mensaje)
    {
        var separador = mensaje.IndexOf("\n\n", StringComparison.Ordinal);
        var cuerpo = mensaje[(separador + 2)..].Trim();
        return mensaje.Contains("Content-Transfer-Encoding: base64", StringComparison.OrdinalIgnoreCase)
            ? Encoding.UTF8.GetString(Convert.FromBase64String(cuerpo))
            : cuerpo.Replace("=\n", "");
    }

    private sealed class ProviderEnMemoria(
        DbContextOptions<ApplicationDbContext> options, IConfiguration config, IHttpContextAccessor http, EmpresaContext empresa)
        : DbContextProvider(config, http, empresa)
    {
        internal override DbContextOptions<ApplicationDbContext> CrearOpciones() => options;
    }
}
