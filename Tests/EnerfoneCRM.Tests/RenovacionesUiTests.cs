using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using EnerfoneCRM.Components.Pages;
using EnerfoneCRM.Components.Shared;
using EnerfoneCRM.Models;
using EnerfoneCRM.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Xunit;

namespace EnerfoneCRM.Tests;

public class RenovacionesUiTests
{
    [Theory]
    [InlineData("Administrador", true, true)]
    [InlineData("Backoffice", true, true)]
    [InlineData("Backoffice", false, false)]
    [InlineData("Colaborador", true, true)]
    [InlineData("Proveedor", true, false)]
    [InlineData("Director comercial", true, false)]
    public void AccesoLimitadoARolesAutorizados(string rol, bool permiso, bool acceso)
    {
        var pagina = new Renovaciones();
        InyectarAuth(pagina, rol, permiso);
        Campo(pagina, "cargandoSesion").SetValue(pagina, false);
        Assert.Equal(acceso, !Contenido(pagina).Contains("No tienes acceso a renovaciones."));
    }

    [Fact]
    public void ResumenCalculaAniversarioBisiestoYMuestraHistorialYDescarte()
    {
        var resumen = new ResumenRenovacion
        {
            Contrato = new Contrato
            {
                FechaActivo = new DateTime(2028, 2, 29),
                EsRenovacion = true,
                ContratoOrigenId = 12,
                RenovadoPorId = 14,
                NumeroRenovacion = 1,
                RenovacionComisionable = false,
                RenovacionDescartada = true,
                RenovacionDescartadaMotivo = "No interesado"
            }
        };
        InyectarAuth(resumen, "Backoffice", true);
        var contenido = Contenido(resumen);
        Assert.Contains("28/02/2029", contenido);
        Assert.Contains("No interesado", contenido);
        Assert.Contains("Reabrir renovación", contenido);
        Assert.Contains("/contratos/energia?id=12", contenido);
        Assert.Contains("/contratos/energia?id=14", contenido);
        Assert.Contains("Comisión:", contenido);
    }

    [Fact]
    public void ColaboradorVeDescartePeroNoPuedeReabrirlo()
    {
        var resumen = new ResumenRenovacion { Contrato = new Contrato { RenovacionDescartada = true, RenovacionDescartadaMotivo = "Baja" } };
        InyectarAuth(resumen, "Colaborador", true);
        var contenido = Contenido(resumen);
        Assert.Contains("Baja", contenido);
        Assert.DoesNotContain("Reabrir renovación", contenido);
    }

    [Fact]
    public void AccionesYDiasSonPrimerasColumnasYSeMuestranDiezFilas()
    {
        var pagina = PaginaConFilas(26);
        var contenido = Contenido(pagina);
        var cabeceras = Regex.Matches(contenido, @"<th\b[^>]*>(.*?)</th>")
            .Select(m => m.Groups[1].Value).Take(3);
        Assert.Equal(new[] { "Acciones", "Días", "Código" }, cabeceras);
        Assert.Equal(10, Regex.Matches(contenido, @"R10\d{2}").Count);
        Assert.Contains("R1001", contenido);
        Assert.DoesNotContain("R1011", contenido);
        Assert.Contains("Mostrando 1 - 10 de 26 contratos", contenido);
    }

    [Fact]
    public void CambiarPaginaMuestraSoloLasFilasCorrespondientesIncluidaLaUltima()
    {
        var pagina = PaginaConFilas(26);
        Invocar(pagina, "CambiarPagina", 2);
        var segunda = Contenido(pagina);
        Assert.Equal(10, Regex.Matches(segunda, @"R10\d{2}").Count);
        Assert.Contains("R1011", segunda);
        Assert.DoesNotContain("R1001", segunda);
        Assert.Contains("Mostrando 11 - 20 de 26 contratos", segunda);
        Invocar(pagina, "CambiarPagina", 3);
        var ultima = Contenido(pagina);
        Assert.Equal(6, Regex.Matches(ultima, @"R10\d{2}").Count);
        Assert.Contains("R1026", ultima);
        Assert.Contains("Mostrando 21 - 26 de 26 contratos", ultima);
    }

    [Theory]
    [InlineData("25", 25)]
    [InlineData("50", 26)]
    public void CambiarCantidadVuelveAPrimeraPagina(string cantidad, int visibles)
    {
        var pagina = PaginaConFilas(26);
        Invocar(pagina, "CambiarPagina", 3);
        Invocar(pagina, "CambiarElementosPorPaginaEvento", new ChangeEventArgs { Value = cantidad });
        var contenido = Contenido(pagina);
        Assert.Equal(visibles, Regex.Matches(contenido, @"R10\d{2}").Count);
        Assert.Contains("R1001", contenido);
        Assert.Contains($"Mostrando 1 - {visibles} de 26 contratos", contenido);
    }

    [Fact]
    public void PaginacionAjustaLimitesCuandoQuedanMenosResultadosONinguno()
    {
        var pagina = PaginaConFilas(26);
        Invocar(pagina, "CambiarPagina", 3);
        var filas = (List<FilaRenovacion>)Campo(pagina, "filas").GetValue(pagina)!;
        Campo(pagina, "filas").SetValue(pagina, filas.Take(18).ToList());
        Invocar(pagina, "CambiarPagina", 3);
        var reducido = Contenido(pagina);
        Assert.Equal(8, Regex.Matches(reducido, @"R10\d{2}").Count);
        Assert.Contains("Mostrando 11 - 18 de 18 contratos", reducido);
        Campo(pagina, "filas").SetValue(pagina, new List<FilaRenovacion>());
        Invocar(pagina, "CambiarPagina", 2);
        var vacio = Contenido(pagina);
        Assert.Contains("Mostrando 0 - 0 de 0 contratos", vacio);
        Assert.DoesNotContain("Paginación de renovaciones", vacio);
    }

    private static Renovaciones PaginaConFilas(int cantidad)
    {
        var pagina = new Renovaciones();
        InyectarAuth(pagina, "Administrador", true);
        Campo(pagina, "cargandoSesion").SetValue(pagina, false);
        Campo(pagina, "filas").SetValue(pagina, Enumerable.Range(1001, cantidad).Select(id =>
            new FilaRenovacion(new Contrato { Id = id, EsRenovacion = true, Estado = "Liquidado" },
                DateTime.Today, 0, $"Cliente {id}", "12345678Z", "Colaborador", "Luz", true)).ToList());
        return pagina;
    }

    private static void Invocar(Renovaciones pagina, string nombre, object argumento) =>
        typeof(Renovaciones).GetMethod(nombre, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(pagina, new[] { argumento });

    private static void InyectarAuth(ComponentBase componente, string rol, bool permiso)
    {
        var auth = (AuthService)RuntimeHelpers.GetUninitializedObject(typeof(AuthService));
        Campo(auth, "_usuarioActual").SetValue(auth, new Usuario { Rol = rol, PuedeVerContratos = permiso });
        var empresa = new EmpresaContext();
        typeof(EmpresaContext).GetMethod("Establecer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(empresa, new object[] { 1, false });
        Campo(auth, "_empresaContext").SetValue(auth, empresa);
        componente.GetType().GetProperty("AuthService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(componente, auth);
    }

    private static FieldInfo Campo(object objeto, string nombre) => objeto.GetType().GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)!;

#pragma warning disable BL0006
    private static string Contenido(ComponentBase componente)
    {
        using var builder = new RenderTreeBuilder();
        componente.GetType().GetMethod("BuildRenderTree", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(componente, new object[] { builder });
        var frames = builder.GetFrames();
        var texto = new StringBuilder();
        foreach (var frame in frames.Array.Take(frames.Count))
        {
            if (frame.FrameType == RenderTreeFrameType.Text) texto.Append(frame.TextContent);
            if (frame.FrameType == RenderTreeFrameType.Markup) texto.Append(frame.MarkupContent);
            if (frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeValue is string valor) texto.Append(valor);
        }
        return texto.ToString();
    }
#pragma warning restore BL0006
}
