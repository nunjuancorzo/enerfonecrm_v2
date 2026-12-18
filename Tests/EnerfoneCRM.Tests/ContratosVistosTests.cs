using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using EnerfoneCRM.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EnerfoneCRM.Tests;

public class ContratosVistosTests
{
    [Fact]
    public async Task LecturasPersistenPorUsuarioYEmpresaYUnaModificacionNuevaVuelveASerAviso()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var fecha = new DateTime(2026, 8, 1, 10, 0, 0);
        using (var context = new ApplicationDbContext(options, 1, esSuperAdmin: true))
        {
            context.Usuarios.AddRange(new Usuario { Id = 10, NombreUsuario = "usuario1" }, new Usuario { Id = 11, NombreUsuario = "usuario2" });
            context.Contratos.Add(new Contrato { Id = 100, FechaModificacion = fecha });
            context.SaveChanges();
        }
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 20, NombreUsuario = "usuario3" });
            context.Contratos.Add(new Contrato { Id = 200, FechaModificacion = fecha });
            context.SaveChanges();
        }

        using (var context = new ApplicationDbContext(options, 1))
            await ContratosVistosService.GuardarAsync(context, 10, new Dictionary<int, DateTime> { [100] = fecha, [200] = fecha.AddDays(10) });

        using (var context = new ApplicationDbContext(options, 1))
        {
            var vistos = await ContratosVistosService.ObtenerAsync(context, 10);
            Assert.Equal(fecha, Assert.Single(vistos).Value);
            Assert.Empty(await ContratosVistosService.ObtenerAsync(context, 11));
            var contrato = await context.Contratos.SingleAsync(c => c.Id == 100);
            contrato.FechaModificacion = fecha.AddDays(1);
            await context.SaveChangesAsync();
        }
        using (var context = new ApplicationDbContext(options, 2))
            Assert.Empty(await ContratosVistosService.ObtenerAsync(context, 20));
        using (var context = new ApplicationDbContext(options, 1))
        {
            var vistos = await ContratosVistosService.ObtenerAsync(context, 10);
            var contrato = await context.Contratos.SingleAsync(c => c.Id == 100);
            Assert.True(vistos[100] < contrato.FechaModificacion);
            await ContratosVistosService.GuardarAsync(context, 10, new Dictionary<int, DateTime> { [100] = fecha.AddDays(1) });
        }
        using (var context = new ApplicationDbContext(options, 1))
        {
            await ContratosVistosService.GuardarAsync(context, 10, new Dictionary<int, DateTime> { [100] = fecha });
            Assert.Equal(fecha.AddDays(1), (await ContratosVistosService.ObtenerAsync(context, 10))[100]);
        }
    }

    [Fact]
    public async Task ImportacionNoMarcaComoLeidasModificacionesFuturas()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var fecha = new DateTime(2026, 8, 1);
        using (var context = new ApplicationDbContext(options, 1, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 10, NombreUsuario = "usuario" });
            context.Contratos.Add(new Contrato { Id = 100, FechaModificacion = fecha });
            context.SaveChanges();
        }
        using (var context = new ApplicationDbContext(options, 1))
        {
            await ContratosVistosService.GuardarAsync(context, 10, new Dictionary<int, DateTime> { [100] = fecha.AddDays(10) });
            Assert.Equal(fecha, (await ContratosVistosService.ObtenerAsync(context, 10))[100]);
        }
    }
}
