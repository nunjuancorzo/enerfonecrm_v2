using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using Microsoft.EntityFrameworkCore;

namespace EnerfoneCRM.Services;

public sealed class BajaLiquidacionException(string mensaje) : InvalidOperationException(mensaje);

internal static class GestionBajaLiquidacion
{
    internal static async Task AplicarAsync(ApplicationDbContext context, Contrato original, Contrato actualizado)
    {
        if (actualizado.Estado != "Baja" || original.Estado == "Baja")
            return;

        if (!actualizado.FechaBaja.HasValue)
            throw new BajaLiquidacionException("La fecha de baja es obligatoria.");

        var detalles = await context.DetallesComisionLiquidacion
            .Where(d => d.ContratoId == original.Id).ToListAsync();
        var ids = detalles.Select(d => d.HistoricoLiquidacionId).Distinct().ToList();
        if (original.HistoricoLiquidacionId.HasValue && !ids.Contains(original.HistoricoLiquidacionId.Value))
            throw new BajaLiquidacionException("La liquidación vinculada no tiene un desglose de este contrato. Revísela antes de darlo de baja.");

        var liquidaciones = await context.HistoricoLiquidaciones
            .Where(l => ids.Contains(l.Id)).ToListAsync();
        if (liquidaciones.Count != ids.Count)
            throw new BajaLiquidacionException("No se encuentran todas las liquidaciones del contrato. Revise sus comisiones antes de darlo de baja.");

        var principal = liquidaciones.FirstOrDefault(l => l.Id == original.HistoricoLiquidacionId);
        if (original.Estado == "Liquidado" && (principal == null || principal.Estado != "Liquidada"))
            throw new BajaLiquidacionException("No se encuentra el desglose de la liquidación pagada. Revíselo antes de dar de baja el contrato.");

        if (principal != null)
        {
            // Algunas liquidaciones antiguas de jerarquía se crearon sin registrar los contratos.
            var posiblesSinDesglose = await context.HistoricoLiquidaciones
                .Where(l => l.Id != principal.Id && l.UsuarioId != principal.UsuarioId &&
                    l.AprobadoPorId == principal.UsuarioId && l.FechaAprobacion >= principal.FechaAprobacion &&
                    !context.DetallesComisionLiquidacion.Any(d => d.HistoricoLiquidacionId == l.Id))
                .AnyAsync();
            if (posiblesSinDesglose)
                throw new BajaLiquidacionException("Existen liquidaciones de la jerarquía sin desglose por contrato. Revíselo antes de darlo de baja.");
        }

        var tarifas = liquidaciones.Any(l => l.Estado == "Liquidada")
            ? await ObtenerTarifasAsync(context, actualizado)
            : new List<TarifaBaja>();
        if (tarifas.Any(t => t.Dias > 0) && !original.FechaActivo.HasValue)
            throw new BajaLiquidacionException("Falta la fecha de activación necesaria para calcular la penalización de la baja.");
        if (original.FechaActivo.HasValue && actualizado.FechaBaja.Value.Date < original.FechaActivo.Value.Date)
            throw new BajaLiquidacionException("La fecha de baja no puede ser anterior a la fecha de activación.");

        foreach (var liquidacion in liquidaciones)
        {
            var registros = detalles.Where(d => d.HistoricoLiquidacionId == liquidacion.Id).ToList();
            if (registros.Count != 1)
                throw new BajaLiquidacionException($"La liquidación {liquidacion.Id} no tiene un único desglose para el contrato. Revísela antes de continuar.");

            var detalle = registros[0];
            var importe = ImporteBeneficiario(detalle, liquidacion, original.HistoricoLiquidacionId);
            if (!importe.HasValue || importe < 0)
                throw new BajaLiquidacionException($"No se puede determinar la comisión del beneficiario en la liquidación {liquidacion.Id}.");

            if (liquidacion.Estado == "Liquidada")
            {
                if (importe == 0) continue;
                var existe = await context.Decomisiones.AnyAsync(d =>
                    d.ContratoId == original.Id && d.UsuarioId == liquidacion.UsuarioId &&
                    d.LiquidacionOriginalId == liquidacion.Id && d.Estado != "Cancelada");
                if (existe) continue;

                decimal asignado = 0;
                decimal sumaBases = tarifas.Sum(t => t.Base);
                for (int i = 0; i < tarifas.Count; i++)
                {
                    var tarifa = tarifas[i];
                    decimal parte = tarifas.Count == 1 ? importe.Value :
                        i == tarifas.Count - 1 ? importe.Value - asignado :
                        Math.Round(importe.Value * tarifa.Base / sumaBases, 2);
                    asignado += parte;
                    if (tarifa.Dias <= 0 || parte == 0) continue;
                    int dias = (actualizado.FechaBaja.Value.Date - original.FechaActivo!.Value.Date).Days;
                    int pendientes = Math.Max(0, tarifa.Dias - dias);
                    if (pendientes == 0) continue;
                    decimal descuento = tarifa.Tipo == "Proporcional"
                        ? Math.Round(parte * pendientes / tarifa.Dias, 2)
                        : parte;
                    if (descuento == 0) continue;

                    context.Decomisiones.Add(new Decomision
                    {
                        ContratoId = original.Id,
                        UsuarioId = liquidacion.UsuarioId,
                        NombreUsuario = liquidacion.UsuarioNombre,
                        LiquidacionOriginalId = liquidacion.Id,
                        TipoDecomision = tarifa.Tipo,
                        ComisionOriginal = parte,
                        ImporteDecomision = descuento,
                        Diaspenalizacion = tarifa.Dias,
                        DiasActivo = dias,
                        DiasPendientes = pendientes,
                        FechaAlta = original.FechaActivo,
                        FechaBaja = actualizado.FechaBaja.Value,
                        Estado = "Pendiente",
                        TipoContrato = original.Tipo,
                        Observaciones = tarifas.Count > 1 ? $"Parte correspondiente a {tarifa.Nombre}." : null
                    });
                }
            }
            else if (liquidacion.Estado is "Pendiente" or "Aceptada" or "En incidencia")
            {
                if (!liquidacion.TotalComisiones.HasValue || liquidacion.CantidadContratos <= 0)
                    throw new BajaLiquidacionException($"Los totales de la liquidación {liquidacion.Id} son incompletos. Revísela antes de continuar.");
                liquidacion.TotalComisiones -= importe.Value;
                liquidacion.CantidadContratos--;
                switch (original.Tipo?.ToLowerInvariant())
                {
                    case "energia" or "energía": liquidacion.ContratosEnergia = Math.Max(0, liquidacion.ContratosEnergia - 1); break;
                    case "telefonia" or "telefonía": liquidacion.ContratosTelefonia = Math.Max(0, liquidacion.ContratosTelefonia - 1); break;
                    case "alarma": liquidacion.ContratosAlarmas = Math.Max(0, liquidacion.ContratosAlarmas - 1); break;
                }
                context.DetallesComisionLiquidacion.Remove(detalle);
                if (actualizado.HistoricoLiquidacionId == liquidacion.Id)
                    actualizado.HistoricoLiquidacionId = null;
            }
            else
                throw new BajaLiquidacionException($"El estado «{liquidacion.Estado}» de la liquidación {liquidacion.Id} requiere revisión manual.");
        }
    }

    internal sealed record TarifaBaja(string Nombre, decimal Base, int Dias, string Tipo);

    internal static async Task<List<TarifaBaja>> ObtenerTarifasAsync(ApplicationDbContext context, Contrato contrato)
    {
        var tarifas = new List<TarifaBaja>();
        void Agregar(string nombre, decimal importe, int? dias, string? tipo)
        {
            if (dias < 0 || (dias > 0 && tipo is not ("Total" or "Proporcional")))
                throw new BajaLiquidacionException($"La penalización de la tarifa de {nombre} no es válida. Revísela antes de continuar.");
            tarifas.Add(new TarifaBaja(nombre, importe, dias ?? 0, tipo ?? "Total"));
        }

        switch (contrato.Tipo?.ToLowerInvariant())
        {
            case "energia" or "energía":
                if (contrato.EnTarifaId.HasValue || !string.IsNullOrWhiteSpace(contrato.EnTarifa))
                {
                    var consulta = contrato.EnTarifaId.HasValue
                        ? context.TarifasLuz.Where(t => t.Id == contrato.EnTarifaId)
                        : context.TarifasLuz.Where(t => t.Nombre == contrato.EnTarifa && t.Empresa == contrato.EnComercializadora);
                    var coincidencias = await consulta.Take(2).ToListAsync();
                    if (coincidencias.Count != 1 || (!string.IsNullOrWhiteSpace(contrato.EnTarifa) && coincidencias[0].Nombre != contrato.EnTarifa))
                        throw new BajaLiquidacionException("No se puede identificar de forma fiable la tarifa de luz. Revísela antes de dar de baja el contrato.");
                    var t = coincidencias[0];
                    Agregar("luz", t.Comision, t.DiasPenalizacion, t.TipoPenalizacion);
                }
                if (contrato.EnTarifaGasId.HasValue || !string.IsNullOrWhiteSpace(contrato.EnTarifaGas))
                {
                    var consulta = contrato.EnTarifaGasId.HasValue
                        ? context.TarifasGas.Where(t => t.Id == contrato.EnTarifaGasId)
                        : context.TarifasGas.Where(t => t.Nombre == contrato.EnTarifaGas && t.Empresa == contrato.EnComercializadora);
                    var coincidencias = await consulta.Take(2).ToListAsync();
                    if (coincidencias.Count != 1 || (!string.IsNullOrWhiteSpace(contrato.EnTarifaGas) && coincidencias[0].Nombre != contrato.EnTarifaGas))
                        throw new BajaLiquidacionException("No se puede identificar de forma fiable la tarifa de gas. Revísela antes de dar de baja el contrato.");
                    var t = coincidencias[0];
                    Agregar("gas", t.Comision, t.DiasPenalizacion, t.TipoPenalizacion);
                }
                if (tarifas.Count == 2 && (tarifas.Any(t => t.Base < 0) || tarifas.Sum(t => t.Base) <= 0))
                    throw new BajaLiquidacionException("Las comisiones de las tarifas de luz y gas no permiten prorratear el importe pagado. Revísenlas antes de continuar.");
                break;
            case "telefonia" or "telefonía":
            {
                var consulta = contrato.TarifaTelId.HasValue
                    ? context.TarifasTelefonia.Where(t => t.Id == contrato.TarifaTelId)
                    : context.TarifasTelefonia.Where(t => t.Tarifa == contrato.TarifaTel && t.Compania == contrato.OperadoraTel);
                var coincidencias = await consulta.Take(2).ToListAsync();
                if (coincidencias.Count != 1)
                    throw new BajaLiquidacionException("No se puede identificar la tarifa de telefonía. Revísela antes de continuar.");
                var t = coincidencias[0];
                Agregar("telefonía", t.ComisionNew, t.DiasPenalizacion, t.TipoPenalizacion);
                break;
            }
            case "alarma" or "alarmas":
            {
                var consulta = contrato.KitAlarmaId.HasValue
                    ? context.TarifasAlarmas.Where(t => t.Id == contrato.KitAlarmaId)
                    : context.TarifasAlarmas.Where(t => t.NombreTarifa == contrato.KitAlarma && t.Empresa == contrato.EmpresaAlarma);
                var coincidencias = await consulta.Take(2).ToListAsync();
                if (coincidencias.Count != 1)
                    throw new BajaLiquidacionException("No se puede identificar la tarifa de alarma. Revísela antes de continuar.");
                var t = coincidencias[0];
                Agregar("alarma", t.Comision ?? 0, t.DiasPenalizacion, t.TipoPenalizacion);
                break;
            }
        }
        if (tarifas.Count == 0)
            throw new BajaLiquidacionException("No se puede identificar la tarifa del contrato liquidado. Revísela antes de continuar.");
        return tarifas;
    }

    private static decimal? ImporteBeneficiario(DetalleComisionLiquidacion detalle, HistoricoLiquidacion liquidacion, int? principalId)
    {
        int id = liquidacion.UsuarioId;
        if (detalle.ColaboradorId == id || (detalle.ColaboradorId == 0 && principalId == liquidacion.Id))
            return detalle.ComisionColaborador;
        if (detalle.GestorId == id) return detalle.ComisionGestor;
        if (detalle.JefeVentasId == id) return detalle.ComisionJefeVentas;
        if (detalle.DirectorComercialId == id) return detalle.ComisionDirectorComercial;
        if (detalle.AdministradorId == id) return detalle.ComisionAdministrador;
        return null;
    }
}
