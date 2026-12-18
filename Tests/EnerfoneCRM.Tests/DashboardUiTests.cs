using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using EnerfoneCRM.Components.Pages;
using EnerfoneCRM.Models;
using EnerfoneCRM.Services;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Xunit;

namespace EnerfoneCRM.Tests;

public class DashboardUiTests
{
    [Fact]
    public void CaducadosCoincidenConRenovacionesYNoConElEstadoBaja()
    {
        var hoy = new DateTime(2026, 12, 17);
        var config = new RenovacionesConfiguracion { EstadosVisibles = "Liquidado,Activo" };
        var contrato = new Contrato { Tipo = "energia", Estado = "Liquidado", FechaActivo = hoy.AddYears(-1).AddDays(-1) };
        Assert.True(DashboardContratosService.Caducado(contrato, config, hoy));
        contrato.FechaActivo = hoy.AddYears(-1);
        Assert.False(DashboardContratosService.Caducado(contrato, config, hoy));
        contrato.FechaActivo = hoy.AddYears(-1).AddDays(-1);
        contrato.RenovadoPorId = 10;
        Assert.False(DashboardContratosService.Caducado(contrato, config, hoy));
        contrato.RenovadoPorId = null;
        contrato.RenovacionDescartada = true;
        Assert.False(DashboardContratosService.Caducado(contrato, config, hoy));
        contrato.RenovacionDescartada = false;
        contrato.Estado = "Baja";
        Assert.False(DashboardContratosService.Caducado(contrato, config, hoy));
        contrato.Estado = "Liquidado";
        contrato.Tipo = "telefonia";
        Assert.False(DashboardContratosService.Caducado(contrato, config, hoy));
        contrato.Tipo = "energia";
        contrato.FechaActivo = null;
        Assert.False(DashboardContratosService.Caducado(contrato, config, hoy));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void GraficoAgrupaPorCreacionIncluyeMesesVaciosYCambioDeAnio(int cantidad)
    {
        var hoy = new DateTime(2026, 2, 15);
        var datos = new[]
        {
            new Contrato { Id = 1, Tipo = "energia", Estado = "Activo", FechaCreacion = new DateTime(2025, 12, 31, 23, 59, 59) },
            new Contrato { Id = 2, Tipo = "telefonia", Estado = "Act/Facturable", FechaCreacion = new DateTime(2026, 2, 1) },
            new Contrato { Id = 3, Tipo = "energia", Estado = "Liquidado", FechaCreacion = new DateTime(2026, 2, 2), FechaActivo = new DateTime(2025, 2, 14) },
            new Contrato { Id = 4, Tipo = "energia", Estado = "Activo", FechaCreacion = null },
            new Contrato { Id = 5, Tipo = "energia", Estado = "Activo", FechaCreacion = new DateTime(2026, 3, 1) }
        };
        var config = new RenovacionesConfiguracion();
        var meses = DashboardContratosService.Meses(datos, config, hoy, cantidad);
        Assert.Equal(cantidad, meses.Count);
        Assert.Equal(1, meses.Single(m => m.Desde == new DateTime(2025, 12, 1)).Activos);
        Assert.Equal(0, meses.Single(m => m.Desde == new DateTime(2026, 1, 1)).Activos);
        Assert.Equal(2, meses.Sum(m => m.Activos));
        Assert.Equal(1, meses.Sum(m => m.Caducados));
        foreach (var mes in meses)
        {
            Assert.Equal(mes.Activos, DashboardContratosService.Filtrar(datos, config, hoy, grupo: "activos", desde: mes.Desde, hasta: mes.Hasta).Count());
            Assert.Equal(mes.Caducados, DashboardContratosService.Filtrar(datos, config, hoy, grupo: "caducados", desde: mes.Desde, hasta: mes.Hasta).Count());
        }
    }

    [Fact]
    public void FiltrosDeEstadoModalidadYCompaniaSeleccionanLosMismosRegistrosQueLasTarjetas()
    {
        var contratos = new[]
        {
            new Contrato { Id = 1, Tipo = "energia", Estado = "Pte Carga", EnComercializadora = "Compañía & Luz" },
            new Contrato { Id = 2, Tipo = "telefonia", Estado = "Activo", OperadoraTel = "Compañía & Luz" },
            new Contrato { Id = 3, Tipo = "alarma", Estado = "Pte Carga", EmpresaAlarma = "Seguridad" }
        };
        Assert.Equal(2, DashboardContratosService.Filtrar(contratos, new(), DateTime.Today, estado: "Pte Carga").Count());
        Assert.Equal(2, DashboardContratosService.Filtrar(contratos, new(), DateTime.Today, compania: "Compañía & Luz").Count());
        Assert.Equal(2, Assert.Single(DashboardContratosService.Filtrar(contratos, new(), DateTime.Today,
            modalidad: "telefonia", compania: "Compañía & Luz")).Id);
    }

    [Fact]
    public void DashboardRenderizaLosTresBloquesNuevosYEnlazaElEstadoSinPerderCaracteres()
    {
        var pagina = PrepararPagina("Administrador", 1, "admin");
        Campo(pagina, "contratosDashboard").SetValue(pagina, new List<Contrato>
        {
            new() { Id = 1, Tipo = "energia", Estado = "Act/Facturable", EnComercializadora = "Luz", FechaCreacion = DateTime.Today }
        });
        var contenido = Contenido(pagina);
        Assert.Contains("Contratos por estado", contenido);
        Assert.Contains("Cartera por compañía", contenido);
        Assert.Contains("Activos y caducados", contenido);
        var ruta = (string)typeof(Home).GetMethod("Listado", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object?[] { null, "Act/Facturable", "Luz & Gas", null, null, null })!;
        var query = System.Web.HttpUtility.ParseQueryString(new Uri("http://localhost" + ruta).Query);
        Assert.Equal("Act/Facturable", query["estado"]);
        Assert.Equal("Luz & Gas", query["compania"]);
    }

    [Fact]
    public void ListadoRespetaFiltrosDelDashboardYPaginaLosResultados()
    {
        var inicio = PrepararPagina("Administrador", 1, "admin");
        var pagina = new ContratosResumen { Modalidad = "telefonia", Compania = "Operadora" };
        var auth = typeof(Home).GetProperty("AuthService", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(inicio);
        typeof(ContratosResumen).GetProperty("AuthService", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(pagina, auth);
        Campo(pagina, "cargando").SetValue(pagina, false);
        Campo(pagina, "contratos").SetValue(pagina, Enumerable.Range(1, 26).Select(id =>
            new Contrato { Id = id, NombreCliente = $"Cliente-{id:D2}", Tipo = "telefonia", OperadoraTel = "Operadora", Estado = "Activo" })
            .Append(new Contrato { Id = 27, Tipo = "energia", NombreCliente = "Cliente ajeno al filtro", EnComercializadora = "Operadora" }).ToList());
        var primera = Contenido(pagina);
        Assert.Contains("26 contratos", primera);
        Assert.DoesNotContain("Cliente ajeno al filtro", primera);
        Assert.DoesNotContain("Cliente-01", primera);
        Assert.Contains("Cliente-26", primera);
        Campo(pagina, "pagina").SetValue(pagina, 2);
        var segunda = Contenido(pagina);
        Assert.Contains("Cliente-01", segunda);
        Assert.DoesNotContain("Cliente-26", segunda);
    }

    [Theory]
    [InlineData("Administrador", 1, "admin", false)]
    [InlineData("Administrador", -1, "superadmin", false)]
    [InlineData("Backoffice", 2, "backoffice", false)]
    [InlineData("Colaborador", 3, "colaborador", true)]
    [InlineData("Director comercial", 4, "director", true)]
    [InlineData("Proveedor", 5, "proveedor", true)]
    public void ComisionFacturableSeMuestraSoloParaLosRolesCorrespondientes(string rol, int id, string usuario, bool visible)
    {
        var pagina = PrepararPagina(rol, id, usuario);
        Campo(pagina, "comisionTotal").SetValue(pagina, 123.45m);

        var contenido = Contenido(pagina);
        Assert.Contains("Comisión facturable", contenido);
        if (visible)
            Assert.Contains("123,45 €", contenido);
        else
            Assert.DoesNotContain("€", contenido);
    }

    private static Home PrepararPagina(string rol, int id, string usuario)
    {
        var auth = (AuthService)RuntimeHelpers.GetUninitializedObject(typeof(AuthService));
        Campo(auth, "_usuarioActual").SetValue(auth, new Usuario { Id = id, NombreUsuario = usuario, Rol = rol });
        Campo(auth, "_empresaContext").SetValue(auth, new EmpresaContext());
        var pagina = new Home();
        typeof(Home).GetProperty("AuthService", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(pagina, auth);
        Campo(pagina, "cargandoSesion").SetValue(pagina, false);
        Campo(pagina, "cargandoDashboard").SetValue(pagina, false);
        return pagina;
    }

    private static FieldInfo Campo(object objeto, string nombre) =>
        objeto.GetType().GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)!;

#pragma warning disable BL0006
    private static string Contenido(object pagina)
    {
        using var builder = new RenderTreeBuilder();
        pagina.GetType().GetMethod("BuildRenderTree", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(pagina, new object[] { builder });
        var frames = builder.GetFrames();
        var texto = new StringBuilder();
        foreach (var frame in frames.Array.Take(frames.Count))
        {
            if (frame.FrameType == RenderTreeFrameType.Text) texto.Append(frame.TextContent);
            if (frame.FrameType == RenderTreeFrameType.Markup) texto.Append(frame.MarkupContent);
        }
        return texto.ToString();
    }
#pragma warning restore BL0006
}
