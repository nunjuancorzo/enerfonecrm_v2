using System;
using System.Threading.Tasks;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using EnerfoneCRM.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EnerfoneCRM.Tests;

public class ValidezDniTests
{
    private static readonly DateTime Hoy = new(2026, 12, 11);

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void FechaSeComparaPorDia(int dias, bool vigente)
    {
        var validez = new ValidezDocumentoIdentidad { FechaValidez = Hoy.AddDays(dias) };
        Assert.True(validez.Informada);
        Assert.Equal(vigente, validez.EstaVigente(Hoy.AddHours(18)));
    }

    [Fact]
    public void SinFechaNoEsVigenteYElPermanenteSi()
    {
        var validez = new ValidezDocumentoIdentidad();
        Assert.False(validez.Informada);
        Assert.False(validez.EstaVigente(Hoy));
        validez.ValidezPermanente = true;
        Assert.True(validez.Informada);
        Assert.True(validez.EstaVigente(Hoy));
    }

    [Fact]
    public async Task RechazaDniSinValidezYResuelveNifDelRepresentante()
    {
        var (options, service) = Preparar();
        using (var context = new ApplicationDbContext(options, 1))
        {
            context.Clientes.Add(new Cliente { Id = 1, Nombre = "Empresa", TipoCliente = "Pyme", DniCif = "B12345678", Dni = "12345678Z" });
            context.SaveChanges();
        }

        var invalido = await service.GuardarArchivoAsync(1, "DNIPyme", "dni.pdf", new byte[] { 1 });
        Assert.False(invalido.exito);
        using (var context = new ApplicationDbContext(options, 1))
            Assert.Empty(await context.FicherosClientes.ToListAsync());

        Assert.False((await service.GuardarArchivoAsync(1, "DNIPyme", "dni.pdf", new byte[] { 1 }, Hoy, nifDocumento: "B12345678")).exito);
        Assert.False((await service.GuardarArchivoAsync(1, "DNIParticular", "dni.pdf", new byte[] { 1 }, Hoy)).exito);
        Assert.False((await service.GuardarArchivoAsync(1, "DNIParticular", "dni.pdf", new byte[] { 1 }, Hoy, nifDocumento: "B12345678")).exito);
        var valido = await service.GuardarArchivoAsync(1, "DNIPyme", "dni.pdf", new byte[] { 1 }, Hoy);
        Assert.True(valido.exito, valido.mensaje);
        Assert.Equal("12345678Z", valido.fichero!.NifDocumento);
        Assert.Null(await service.ObtenerDniVigenteAsync("B12345678", Hoy));
        Assert.Equal("12345678Z", (await service.ObtenerDniVigenteAsync("12345678Z", Hoy))!.NifDocumento);
    }

    [Fact]
    public async Task CargasSucesivasDeDniConservanAmbosArchivos()
    {
        var (options, service) = Preparar();
        using (var context = new ApplicationDbContext(options, 1))
        {
            context.Clientes.Add(new Cliente { Id = 1, Nombre = "Cliente", TipoCliente = "Particular", DniCif = "12345678Z" });
            context.SaveChanges();
        }

        var primero = await service.GuardarArchivoAsync(1, "DNIParticular", "anverso.jpg", new byte[] { 1 }, Hoy);
        var segundo = await service.GuardarArchivoAsync(1, "DNIParticular", "reverso.jpg", new byte[] { 2 }, Hoy);

        Assert.True(primero.exito, primero.mensaje);
        Assert.True(segundo.exito, segundo.mensaje);
        var archivos = await service.ObtenerPorClienteYTipoAsync(1, "DNIParticular");
        Assert.Equal(2, archivos.Count);
        Assert.Equal(new byte[] { 1 }, (await service.DescargarArchivoAsync(primero.fichero!.Id)).contenido);
        Assert.Equal(new byte[] { 2 }, (await service.DescargarArchivoAsync(segundo.fichero!.Id)).contenido);
    }

    [Fact]
    public async Task BuscaSoloDniVigenteDeLaEmpresaYDevuelveMetadatosSinContenido()
    {
        var (options, service) = Preparar();
        using (var context = new ApplicationDbContext(options, 1))
        {
            context.Clientes.Add(new Cliente { Id = 1, Nombre = "Cliente", TipoCliente = "Particular", DniCif = "12345678Z" });
            context.SaveChanges();
            context.FicherosClientes.AddRange(
                Archivo(1, "DNIParticular", null, false),
                Archivo(2, "DNIParticular", Hoy.AddDays(-1), false),
                Archivo(3, "DNIParticular", Hoy, false),
                Archivo(4, "DNIParticular", Hoy.AddDays(5), false),
                Archivo(5, "CIFPyme", null, true));
            context.SaveChanges();
        }
        using (var otra = new ApplicationDbContext(options, 2))
        {
            otra.Clientes.Add(new Cliente { Id = 2, Nombre = "Otro", TipoCliente = "Particular", DniCif = "12345678Z" });
            otra.SaveChanges();
            var ajeno = Archivo(6, "DNIParticular", null, true);
            ajeno.IdCliente = 2;
            otra.FicherosClientes.Add(ajeno);
            otra.SaveChanges();
        }

        var vigente = await service.ObtenerDniVigenteAsync("12345678Z", Hoy.AddHours(20));
        Assert.Equal(4, vigente!.Id);
        Assert.Null(vigente.ContenidoArchivo);
        Assert.Equal(4, (await service.ObtenerDniVigenteAsync(" 12345678z ", Hoy))!.Id);
        Assert.Null(await service.ObtenerDniVigenteAsync("12345678Z", Hoy.AddDays(6)));

        using (var context = new ApplicationDbContext(options, 1))
        {
            context.FicherosClientes.Add(Archivo(7, "DNIParticular", null, true));
            context.SaveChanges();
        }
        Assert.Equal(7, (await service.ObtenerDniVigenteAsync("12345678Z", Hoy))!.Id);
        var listado = await service.ObtenerPorClienteYTipoAsync(1, "DNIParticular");
        Assert.Contains(listado, f => f.Id == 7 && f.ValidezPermanente && f.NifDocumento == "12345678Z" && f.ContenidoArchivo == null);
    }

    private static FicheroCliente Archivo(int id, string tipo, DateTime? fecha, bool permanente) => new()
    {
        Id = id, IdCliente = 1, TipoFichero = tipo, NombreArchivo = "archivo.pdf",
        ContenidoArchivo = new byte[] { 1 }, NifDocumento = "12345678Z",
        FechaValidez = fecha, ValidezPermanente = permanente
    };

    private static (DbContextOptions<ApplicationDbContext>, FicheroClienteService) Preparar()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var empresa = new EmpresaContext();
        empresa.Establecer(1, false);
        return (options, new FicheroClienteService(new ProveedorPrueba(options, empresa)));
    }

    private sealed class ProveedorPrueba(DbContextOptions<ApplicationDbContext> options, EmpresaContext empresa)
        : DbContextProvider(new ConfigurationBuilder().Build(), new HttpContextAccessor(), empresa)
    {
        internal override DbContextOptions<ApplicationDbContext> CrearOpciones() => options;
    }
}
