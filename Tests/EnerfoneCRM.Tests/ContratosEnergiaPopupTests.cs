using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System;
using System.Collections.Generic;
using System.Linq;
using EnerfoneCRM.Components.Layout;
using EnerfoneCRM.Components.Pages;
using EnerfoneCRM.Components.Shared;
using EnerfoneCRM.Models;
using EnerfoneCRM.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Forms;
using Xunit;

namespace EnerfoneCRM.Tests;

public class ContratosEnergiaPopupTests
{
    [Theory]
    [InlineData("ES0021000000000001AA", null, true, false)]
    [InlineData(null, "ES0234000000000002BB", false, true)]
    [InlineData("ES0021000000000001AA", "ES0234000000000002BB", true, true)]
    [InlineData(null, null, false, false)]
    [InlineData(" ", " ", false, false)]
    public void PopupMuestraCupsSegunSuministros(string? cupsLuz, string? cupsGas, bool muestraLuz, bool muestraGas)
    {
        var pagina = new ContratosEnergia();
        var auth = (AuthService)RuntimeHelpers.GetUninitializedObject(typeof(AuthService));
        SetField(auth, "_usuarioActual", new Usuario { Rol = "Administrador" });
        typeof(ContratosEnergia).GetProperty("AuthService", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(pagina, auth);
        SetField(pagina, "cargandoSesion", false);
        SetField(pagina, "contratoInfoFila", new Contrato
        {
            EnCups = cupsLuz,
            EnCupsGas = cupsGas,
            EnTarifa = "Tarifa luz de prueba",
            EnTarifaGas = "Tarifa gas de prueba"
        });

        var contenido = Renderizar(pagina);

        Assert.Equal(muestraLuz, contenido.Contains("CUPS Luz:"));
        Assert.Equal(muestraGas, contenido.Contains("CUPS Gas:"));
        if (muestraLuz) Assert.Contains(cupsLuz!, contenido);
        if (muestraGas) Assert.Contains(cupsGas!, contenido);
        Assert.Contains("Tarifa luz de prueba", contenido);
        Assert.Contains("Tarifa gas de prueba", contenido);
    }

    [Theory]
    [InlineData("Gas", null, "Tarifa gas", true)]
    [InlineData("Gas", "Tarifa luz", null, false)]
    [InlineData("Luz", "Tarifa luz", null, true)]
    [InlineData("Luz y Gas", "Tarifa luz", "Tarifa gas", true)]
    [InlineData("Luz y Gas", "Tarifa luz", null, false)]
    public void ValidarTarifaSegunTipoDeContratacion(
        string tipo,
        string? tarifaLuz,
        string? tarifaGas,
        bool valido)
    {
        var pagina = new ContratosEnergia();
        SetField(pagina, "contratoSeleccionado", new Contrato
        {
            EnTarifa = tarifaLuz,
            EnTarifaGas = tarifaGas
        });
        SetField(pagina, "tipoContratacion", tipo);

        var metodo = typeof(ContratosEnergia).GetMethod(
            "ValidarTarifaObligatoria",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var resultado = (bool)metodo.Invoke(pagina, null)!;

        Assert.Equal(valido, resultado);
        Assert.Equal(valido ? string.Empty : "La tarifa es obligatoria", GetField<string>(pagina, "mensajeError"));
    }

    [Fact]
    public void CerrarModalLimpiaElMensajeDeError()
    {
        var pagina = new ContratosEnergia();
        SetField(pagina, "mensajeError", "La tarifa es obligatoria");

        typeof(ContratosEnergia).GetMethod("CerrarModal", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(pagina, null);

        Assert.Equal(string.Empty, GetField<string>(pagina, "mensajeError"));
    }

    [Theory]
    [InlineData(typeof(ContratosEnergia))]
    [InlineData(typeof(ContratosTelefonia))]
    [InlineData(typeof(ContratosAlarmas))]
    public void FechasYObservacionesSeMuestranEnElResumenSegunEstado(Type tipoPagina)
    {
        var pagina = (ComponentBase)Activator.CreateInstance(tipoPagina)!;
        var auth = (AuthService)RuntimeHelpers.GetUninitializedObject(typeof(AuthService));
        SetField(auth, "_usuarioActual", new Usuario { Rol = "Administrador" });
        tipoPagina.GetProperty("AuthService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pagina, auth);
        SetField(pagina, "cargandoSesion", false);
        SetField(pagina, "mostrarModal", true);
        var contrato = new Contrato { Estado = "Activo" };
        SetField(pagina, "contratoSeleccionado", contrato);

        foreach (var estado in new[] { "Activo", "Baja" })
        {
            contrato.Estado = estado;
            var contenido = RenderizarFormulario(pagina, new EditContext(contrato));
            var etiqueta = estado == "Activo" ? "Fecha de Activación" : "Fecha de baja";
            Assert.Contains(etiqueta, contenido);
            Assert.Contains("Observaciones (opcional)", contenido);
            Assert.True(contenido.IndexOf(etiqueta, StringComparison.Ordinal) < contenido.IndexOf("Fecha Creación", StringComparison.Ordinal));
            Assert.True(contenido.IndexOf("Fecha Creación", StringComparison.Ordinal) < contenido.IndexOf("Observaciones (opcional)", StringComparison.Ordinal));
            Assert.True(contenido.IndexOf("Observaciones (opcional)", StringComparison.Ordinal) < contenido.IndexOf("Última Modificación", StringComparison.Ordinal));
            Assert.DoesNotContain("Dar de Baja Contrato", contenido);
            Assert.True(contenido.IndexOf("Observaciones (opcional)", StringComparison.Ordinal) < contenido.IndexOf("General", StringComparison.Ordinal));
            Assert.DoesNotContain(estado == "Activo" ? "Fecha de baja" : "Fecha de Activación", contenido);
        }

        contrato.Estado = "Pte Validación";
        var pendiente = RenderizarFormulario(pagina, new EditContext(contrato));
        Assert.DoesNotContain("Fecha de Activación", pendiente);
        Assert.DoesNotContain("Fecha de baja", pendiente);
    }

    [Theory]
    [InlineData(typeof(ContratosEnergia))]
    [InlineData(typeof(ContratosTelefonia))]
    [InlineData(typeof(ContratosAlarmas))]
    public void CambiarEstadoProponeFechaBajaYConservaFechasEditadas(Type tipoPagina)
    {
        var pagina = (ComponentBase)Activator.CreateInstance(tipoPagina)!;
        var activacion = new DateTime(2026, 1, 10);
        var baja = new DateTime(2026, 2, 20);
        var contrato = new Contrato { Estado = "Baja", FechaActivo = activacion };
        SetField(pagina, "contratoSeleccionado", contrato);
        var cambiarEstado = tipoPagina.GetMethod("OnEstadoChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;

        cambiarEstado.Invoke(pagina, null);
        Assert.Equal(DateTime.Today, contrato.FechaBaja);
        contrato.FechaBaja = baja;
        contrato.Estado = "Activo";
        cambiarEstado.Invoke(pagina, null);
        Assert.Equal(activacion, GetField<DateTime?>(pagina, "fechaActivacion"));
        var nuevaActivacion = activacion.AddDays(2);
        SetField(pagina, "fechaActivacion", nuevaActivacion);
        contrato.Estado = "Baja";
        cambiarEstado.Invoke(pagina, null);
        contrato.Estado = "Activo";
        cambiarEstado.Invoke(pagina, null);

        Assert.Equal(baja, contrato.FechaBaja);
        Assert.Equal(nuevaActivacion, GetField<DateTime?>(pagina, "fechaActivacion"));
    }

#pragma warning disable BL0005, BL0006
    [Theory]
    [InlineData(typeof(ContratosEnergia))]
    [InlineData(typeof(ContratosTelefonia))]
    [InlineData(typeof(ContratosAlarmas))]
    public void CambioMasivoMuestraCamposDelEstadoSeleccionadoParaCadaContrato(Type tipoPagina)
    {
        var pagina = (ComponentBase)Activator.CreateInstance(tipoPagina)!;
        var auth = (AuthService)RuntimeHelpers.GetUninitializedObject(typeof(AuthService));
        SetField(auth, "_usuarioActual", new Usuario { Rol = "Administrador" });
        tipoPagina.GetProperty("AuthService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pagina, auth);
        SetField(pagina, "cargandoSesion", false);
        SetField(pagina, "mostrarModalCambioEstadoMasivo", true);
        var cambios = new List<CambioEstadoContrato>
        {
            new(new Contrato { Id = 1 }),
            new(new Contrato { Id = 2 })
        };
        SetField(pagina, "cambiosEstadoMasivo", cambios);

        foreach (var (estado, tipoInput) in new[]
        {
            ("Activo", "date"), ("Baja", "date"), ("Act/Facturable", "number"), ("Pte Firma", "")
        })
        {
            SetField(pagina, "nuevoEstadoMasivo", estado);
            using var paginaBuilder = new RenderTreeBuilder();
            tipoPagina.GetMethod("BuildRenderTree", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(pagina, new object[] { paginaBuilder });
            var paginaFrames = paginaBuilder.GetFrames();
            var indice = Enumerable.Range(0, paginaFrames.Count)
                .Single(i => paginaFrames.Array[i].FrameType == RenderTreeFrameType.Component
                    && paginaFrames.Array[i].ComponentType == typeof(CamposCambioEstadoMasivo));
            var parametros = Enumerable.Range(indice + 1, paginaFrames.Count - indice - 1)
                .TakeWhile(i => paginaFrames.Array[i].FrameType == RenderTreeFrameType.Attribute)
                .ToDictionary(i => paginaFrames.Array[i].AttributeName, i => paginaFrames.Array[i].AttributeValue);
            Assert.Equal(estado, parametros[nameof(CamposCambioEstadoMasivo.Estado)]);
            Assert.Same(cambios, parametros[nameof(CamposCambioEstadoMasivo.Cambios)]);

            var componente = new CamposCambioEstadoMasivo
            {
                Estado = (string)parametros[nameof(CamposCambioEstadoMasivo.Estado)],
                Cambios = cambios
            };
            using var builder = new RenderTreeBuilder();
            typeof(CamposCambioEstadoMasivo).GetMethod("BuildRenderTree", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(componente, new object[] { builder });
            var frames = builder.GetFrames();
            var tipos = Enumerable.Range(0, frames.Count)
                .Where(i => frames.Array[i].FrameType == RenderTreeFrameType.Attribute
                    && frames.Array[i].AttributeName == "type"
                    && Equals(frames.Array[i].AttributeValue, tipoInput)).Count();
            Assert.Equal(tipoInput == "" ? 0 : 2, tipos);
        }
    }

    [Fact]
    public void ListadoEnergiaMuestraNubeSegunCargaEnPlataforma()
    {
        var pagina = new ContratosEnergia();
        var auth = (AuthService)RuntimeHelpers.GetUninitializedObject(typeof(AuthService));
        SetField(auth, "_usuarioActual", new Usuario { Rol = "Administrador" });
        typeof(ContratosEnergia).GetProperty("AuthService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pagina, auth);
        SetField(pagina, "cargandoSesion", false);
        SetField(pagina, "cargando", false);
        SetField(pagina, "contratosFiltrados", new List<Contrato>
        {
            new() { Id = 1, CargadoEnPlataforma = true },
            new() { Id = 2, CargadoEnPlataforma = false }
        });

        using var builder = new RenderTreeBuilder();
        typeof(ContratosEnergia).GetMethod("BuildRenderTree", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(pagina, new object[] { builder });
        var frames = builder.GetFrames();
        var nubes = Enumerable.Range(0, frames.Count)
            .Where(i => frames.Array[i].FrameType == RenderTreeFrameType.Element && frames.Array[i].ElementName == "i")
            .Select(i => Enumerable.Range(i + 1, frames.Count - i - 1)
                .TakeWhile(j => frames.Array[j].FrameType == RenderTreeFrameType.Attribute)
                .ToDictionary(j => frames.Array[j].AttributeName, j => frames.Array[j].AttributeValue?.ToString()))
            .Where(atributos => atributos.TryGetValue("class", out var clase) && clase != null && clase.Contains("bi-cloud-check"))
            .ToList();
        Assert.Equal(2, nubes.Count);
        Assert.Contains("text-primary", nubes[0]["class"]);
        Assert.Equal("Contrato cargado en plataforma", nubes[0]["title"]);
        Assert.Contains("text-secondary opacity-50", nubes[1]["class"]);
        Assert.Equal("Contrato no cargado en plataforma", nubes[1]["title"]);
        var contenido = Renderizar(pagina);
        Assert.Contains("contract-signed-header", contenido);
        Assert.Contains("contract-loaded-header", contenido);
        Assert.True(contenido.IndexOf("contract-signed-header", StringComparison.Ordinal) < contenido.IndexOf("contract-loaded-header", StringComparison.Ordinal));
        SetField(pagina, "contratosFiltrados", new List<Contrato>());
        Assert.Contains("colspan=\"11\"", Renderizar(pagina));
    }
#pragma warning restore BL0005, BL0006

    [Fact]
    public void FooterMuestraVersionActualizada()
    {
        var contenido = Renderizar(new Footer());
        Assert.Contains("Versión 30112026", contenido);
        Assert.DoesNotContain("Versión 19112026", contenido);
    }

    [Theory]
    [InlineData(typeof(WizardCrearContratoEnergia))]
    [InlineData(typeof(WizardCrearContratoTelefonia))]
    [InlineData(typeof(WizardCrearContratoAlarmas))]
    public void AsistentesAdaptanFormularioDeCliente(Type tipo)
    {
        var asistente = (ComponentBase)Activator.CreateInstance(tipo)!;
        var cliente = new Cliente { TipoCliente = "Particular" };
        SetField(asistente, "mostrarWizard", true);
        SetField(asistente, "modoCrearCliente", true);
        SetField(asistente, "nuevoCliente", cliente);

        var particular = RenderizarFormulario(asistente, new EditContext(cliente));
        Assert.Contains("Dirección", particular);
        Assert.DoesNotContain("CIF Empresa", particular);
        Assert.DoesNotContain("DNI Representante", particular);
        Assert.DoesNotContain("Escrituras Pyme", particular);

        cliente.TipoCliente = "Pyme";
        var pyme = RenderizarFormulario(asistente, new EditContext(cliente));
        Assert.Contains("CIF Empresa", pyme);
        Assert.Contains("DNI Representante", pyme);
    }

    [Fact]
    public void FichaDeClienteAdaptaCamposAlTipo()
    {
        var pagina = new Clientes();
        var auth = (AuthService)RuntimeHelpers.GetUninitializedObject(typeof(AuthService));
        SetField(auth, "_usuarioActual", new Usuario { Rol = "Administrador" });
        typeof(Clientes).GetProperty("AuthService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pagina, auth);
        SetField(pagina, "cargandoSesion", false);
        SetField(pagina, "mostrarModal", true);
        var cliente = new Cliente { TipoCliente = "Particular" };
        SetField(pagina, "clienteSeleccionado", cliente);

        var particular = RenderizarFormulario(pagina, new EditContext(cliente));
        Assert.DoesNotContain("CIF Empresa", particular);
        Assert.DoesNotContain("DNI Representante", particular);
        Assert.DoesNotContain("Escrituras Pyme", particular);
        cliente.TipoCliente = "Pyme";
        var pyme = RenderizarFormulario(pagina, new EditContext(cliente));
        Assert.Contains("CIF Empresa", pyme);
        Assert.Contains("DNI Representante", pyme);
    }

    private static void SetField(object instancia, string nombre, object valor) =>
        instancia.GetType().GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(instancia, valor);

    private static T GetField<T>(object instancia, string nombre) =>
        (T)instancia.GetType().GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(instancia)!;

    // Inspección del renderizado sin inicializar servicios ni acceder a la base de datos.
#pragma warning disable BL0006
    private static string RenderizarFormulario(ComponentBase componente, EditContext context)
    {
        using var builder = new RenderTreeBuilder();
        componente.GetType().GetMethod("BuildRenderTree", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(componente, new object[] { builder });
        return LeerContenido(builder, context);
    }

    private static string LeerContenido(RenderTreeBuilder builder, EditContext context)
    {
        var frames = builder.GetFrames();
        var contenido = new StringBuilder();
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames.Array[i];
            if (frame.FrameType == RenderTreeFrameType.Text)
                contenido.Append(frame.TextContent);
            else if (frame.FrameType == RenderTreeFrameType.Markup)
                contenido.Append(frame.MarkupContent);
            else if (frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeValue is RenderFragment<EditContext> formulario)
            {
                using var hijo = new RenderTreeBuilder();
                formulario(context)(hijo);
                contenido.Append(LeerContenido(hijo, context));
            }
        }
        return contenido.ToString();
    }

    private static string Renderizar(ComponentBase componente)
    {
        using var builder = new RenderTreeBuilder();
        componente.GetType().GetMethod("BuildRenderTree", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(componente, new object[] { builder });
        var frames = builder.GetFrames();
        var contenido = new StringBuilder();
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames.Array[i];
            if (frame.FrameType == RenderTreeFrameType.Text)
                contenido.Append(frame.TextContent);
            else if (frame.FrameType == RenderTreeFrameType.Markup)
                contenido.Append(frame.MarkupContent);
        }
        return contenido.ToString();
    }
#pragma warning restore BL0006
}
