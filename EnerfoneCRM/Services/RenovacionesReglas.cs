using System.ComponentModel.DataAnnotations;
using EnerfoneCRM.Models;

namespace EnerfoneCRM.Services;

public static class RenovacionesReglas
{
    public static string[] Estados(string valores) =>
        valores.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool ContieneEstado(string valores, string? estado) =>
        Estados(valores).Contains(estado, StringComparer.OrdinalIgnoreCase);

    public static bool PuedeAcceder(Usuario? usuario) =>
        usuario != null && (usuario.Rol == "Administrador" || usuario.Rol == "Colaborador" ||
            usuario.Rol == "Backoffice" && usuario.PuedeVerContratos);

    public static bool PuedeVer(Usuario? usuario, Contrato contrato) =>
        PuedeAcceder(usuario) && (usuario!.Rol != "Colaborador" || contrato.UsuarioComercialId == usuario.Id);

    public static int DiasRestantes(Contrato contrato, DateTime hoy) =>
        (contrato.FechaActivo!.Value.Date.AddYears(1) - hoy.Date).Days;

    public static bool EsVisible(Contrato contrato, RenovacionesConfiguracion config, int margen, DateTime hoy) =>
        contrato.Tipo == "energia" && contrato.FechaActivo.HasValue &&
        ContieneEstado(config.EstadosVisibles, contrato.Estado) &&
        contrato.RenovadoPorId == null && !contrato.RenovacionDescartada &&
        DiasRestantes(contrato, hoy) <= margen;

    public static string CodigoBusqueda(string? texto)
    {
        var valor = texto?.Trim() ?? "";
        return valor.Length > 1 && (valor[0] == 'R' || valor[0] == 'r') &&
            valor[1..].All(char.IsAsciiDigit) ? valor[1..] : valor;
    }

    public static void ValidarOrigen(Usuario? usuario, Contrato contrato, RenovacionesConfiguracion config)
    {
        if (!PuedeVer(usuario, contrato))
            throw new UnauthorizedAccessException("No tienes permiso para renovar este contrato.");
        if (contrato.RenovadoPorId.HasValue)
            throw new ValidationException("El contrato ya está renovado.");
        if (contrato.RenovacionDescartada)
            throw new ValidationException("La renovación está descartada. Reábrela antes de renovar.");
        if (contrato.Tipo != "energia" || !contrato.FechaActivo.HasValue)
            throw new ValidationException("El contrato debe ser de energía y tener fecha de activación.");
        if (!ContieneEstado(config.EstadosRenovables, contrato.Estado))
            throw new ValidationException("Disponible cuando el contrato esté Liquidado.");
    }

    public static Contrato CrearCopia(Contrato origen, string comercializadora, string estadoInicial, DateTime ahora) =>
        new()
        {
            Tipo = "energia", Estado = estadoInicial, FechaCreacion = ahora, FechaModificacion = ahora,
            FechaAlta = ahora, EsRenovacion = true, ContratoOrigenId = origen.Id,
            NumeroRenovacion = checked(origen.NumeroRenovacion + 1),
            RenovacionComisionable = !string.Equals(origen.EnComercializadora?.Trim(),
                comercializadora.Trim(), StringComparison.OrdinalIgnoreCase),
            IdCliente = origen.IdCliente, NombreCliente = origen.NombreCliente, Dni = origen.Dni,
            Direccion = origen.Direccion, CodigoPostal = origen.CodigoPostal, Telefono = origen.Telefono,
            Iban = origen.Iban, EnIban = origen.EnIban, EnComercializadora = comercializadora,
            Comercial = origen.Comercial, UsuarioComercialId = origen.UsuarioComercialId,
            UsuarioComercializadoraId = origen.UsuarioComercializadoraId,
            EnCups = origen.EnCups, EnCupsGas = origen.EnCupsGas,
            PotenciaContratadaP1 = origen.PotenciaContratadaP1, PotenciaContratadaP2 = origen.PotenciaContratadaP2,
            PotenciaContratadaP3 = origen.PotenciaContratadaP3, PotenciaContratadaP4 = origen.PotenciaContratadaP4,
            PotenciaContratadaP5 = origen.PotenciaContratadaP5, PotenciaContratadaP6 = origen.PotenciaContratadaP6,
            ConsumoAnual = origen.ConsumoAnual, ConsumoAnualGas = origen.ConsumoAnualGas,
            PeajeLuz = origen.PeajeLuz, PeajeGas = origen.PeajeGas,
            TipoOperacion = origen.TipoOperacion, TipoViaInstalacion = origen.TipoViaInstalacion,
            DireccionInstalacionAlarma = origen.DireccionInstalacionAlarma,
            NumeroInstalacion = origen.NumeroInstalacion, EscaleraInstalacion = origen.EscaleraInstalacion,
            PisoInstalacion = origen.PisoInstalacion, PuertaInstalacion = origen.PuertaInstalacion,
            CodigoPostalInstalacion = origen.CodigoPostalInstalacion, ProvinciaInstalacion = origen.ProvinciaInstalacion,
            LocalidadInstalacion = origen.LocalidadInstalacion, AclaradorInstalacion = origen.AclaradorInstalacion,
            TitularIbanDiferente = origen.TitularIbanDiferente, TitularIbanDni = origen.TitularIbanDni,
            TitularIbanNombre = origen.TitularIbanNombre, TitularIbanNumero = origen.TitularIbanNumero,
            EstadoServicio = "No quiere", EstadoServicioGas = "No quiere"
        };
}
