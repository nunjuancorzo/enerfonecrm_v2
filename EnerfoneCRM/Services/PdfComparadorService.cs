using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace EnerfoneCRM.Services;

public class PdfComparadorService
{
    private const string Azul = "#09182E";
    private const string Amarillo = "#FFCC00";
    private const string Fondo = "#F0F3F8";
    private const string Gris = "#56647A";

    public class DatosComparativa
    {
        public string TipoSuministro { get; set; } = "Luz";
        public string NombreEmpresa { get; set; } = string.Empty;
        public string EmailEmpresa { get; set; } = string.Empty;
        public string TelefonoEmpresa { get; set; } = string.Empty;
        public byte[]? LogoEmpresa { get; set; }
        public DateOnly? FechaInicio { get; set; }
        public DateOnly? FechaFin { get; set; }
        public string Notas { get; set; } = string.Empty;
        public List<decimal> PotenciasContratadas { get; set; } = new();
        public List<decimal?> PreciosPotenciaActual { get; set; } = new();
        public List<decimal?> PreciosEnergiaActual { get; set; } = new();
        public string Cups { get; set; } = string.Empty;
        public string NombreCliente { get; set; } = string.Empty;
        public string EmailCliente { get; set; } = string.Empty;
        public string DireccionCliente { get; set; } = string.Empty;
        public string CompaniaActual { get; set; } = string.Empty;
        public string TarifaActual { get; set; } = string.Empty;
        public decimal ConsumoAnual { get; set; }
        public decimal PotenciaPunta { get; set; }
        public decimal PotenciaValle { get; set; }
        public byte[]? LogoCompaniaActual { get; set; }
        public List<OfertaComparativa> Ofertas { get; set; } = new();
    }

    public class OfertaComparativa
    {
        public int Posicion { get; set; }
        public string Empresa { get; set; } = string.Empty;
        public string NombreTarifa { get; set; } = string.Empty;
        public decimal CosteTerminoFijo { get; set; }
        public decimal CostePotencia { get; set; }
        public decimal CosteEnergia { get; set; }
        public decimal CosteMensual { get; set; }
        public decimal CosteActual { get; set; }
        public decimal AhorroMensual { get; set; }
        public decimal AhorroAnual { get; set; }
        public decimal PorcentajeAhorro { get; set; }
        public byte[]? LogoEmpresa { get; set; }
        public ResultadoCalculoComparativa? Calculo { get; set; }
    }

    public byte[] GenerarComparativaPdf(DatosComparativa datos)
    {
        if (datos.Ofertas.Count == 0 || datos.Ofertas.Any(o => o.Calculo == null))
            throw new ArgumentException("La comparativa necesita al menos una oferta con su cálculo completo.");

        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(documento =>
        {
            foreach (var oferta in datos.Ofertas)
            {
                var calculo = oferta.Calculo!;
                documento.Page(page =>
                {
                    ConfigurarPagina(page, datos, "Tu energía, mejor comparada.");
                    page.Content().Column(columna =>
                    {
                        columna.Spacing(10);
                        columna.Item().Element(c => DatosCliente(c, datos, calculo.Days));
                        columna.Item().Row(fila =>
                        {
                            fila.Spacing(12);
                            fila.RelativeItem().Element(c => TarjetaFactura(c, datos, oferta, false));
                            fila.RelativeItem().Element(c => TarjetaFactura(c, datos, oferta, true));
                        });
                        columna.Item().Row(fila =>
                        {
                            fila.Spacing(8);
                            Indicador(fila, "FACTURA ORIGINAL", calculo.Totals.TotalCurrentReal);
                            Indicador(fila, "OFERTA ELEGIDA", calculo.Totals.TotalNaturgy);
                            Indicador(fila, "AHORRO / MES EST.", calculo.Totals.SavingMonthly);
                            Indicador(fila, "AHORRO / AÑO EST.", calculo.Totals.SavingAnnual);
                        });
                        var ahorro = calculo.Totals.SavingPeriod;
                        columna.Item().Background("#DFEAF6").Padding(10)
                            .Text($"{(ahorro >= 0 ? "Ahorro" : "Mayor coste")} en esta factura: {Math.Abs(ahorro):N2} €    ·    {Math.Abs(calculo.Totals.SavingPercentCurrent):N2}% del total")
                            .Bold().FontColor(ahorro >= 0 ? Azul : Colors.Red.Darken2);
                        var contacto = string.Join("  ·  ", new[] { datos.EmailEmpresa, datos.TelefonoEmpresa }.Where(x => !string.IsNullOrWhiteSpace(x)));
                        if (!string.IsNullOrEmpty(contacto))
                            columna.Item().Background(Azul).Padding(10).Column(contactoColumna =>
                            {
                                contactoColumna.Item().Text("CONTACTA PARA EFECTUAR EL CAMBIO").Bold().FontSize(8).FontColor(Amarillo);
                                contactoColumna.Item().Text(contacto).Bold().FontSize(11).FontColor(Colors.White);
                            });
                        columna.Item().Text("Mes estimado = año / 12. Año = diferencia del periodo / días × 365, con consumo y precios constantes.")
                            .FontSize(8).FontColor(Gris);
                    });
                });
                documento.Page(page =>
                {
                    ConfigurarPagina(page, datos, "El detalle de tu comparativa");
                    page.Content().Column(columna =>
                    {
                        columna.Spacing(12);
                        columna.Item().Text(Mostrar(datos.NombreCliente)).Bold().FontSize(14);
                        columna.Item().Text("Mismos consumos, potencias y días. Precios unitarios antes de impuestos.").FontSize(9).FontColor(Gris);
                        columna.Item().Text("ENERGÍA · Consumo y precio por periodo").Bold().FontSize(11);
                        columna.Item().Element(c => TablaPeriodos(c, calculo.EnergyLines, datos.PreciosEnergiaActual, "Consumo (kWh)", "€/kWh"));
                        if (datos.TipoSuministro != "Gas")
                        {
                            columna.Item().Text("POTENCIA · Periodos de contratación").Bold().FontSize(11);
                            columna.Item().Element(c => TablaPeriodos(c, calculo.PowerLines, datos.PreciosPotenciaActual, "Potencia (kW)", "€/kW/día"));
                        }
                        columna.Item().Background(Colors.White).Padding(12).Column(detalle =>
                        {
                            detalle.Spacing(5);
                            detalle.Item().Text("CÓMO SE OBTIENE LA OFERTA").Bold();
                            DesgloseOferta(detalle, datos, calculo);
                            detalle.Item().PaddingTop(4).Text($"TOTAL OFERTA   {calculo.Totals.TotalNaturgy:N2} €").Bold().FontSize(12);
                        });
                        columna.Item().Text("CONDICIONES DE LA TARIFA").Bold().FontSize(10);
                        columna.Item().Text("Consultar las condiciones comerciales y contractuales. Los precios no informados se muestran con un guion. La factura original es el importe declarado, no una reconstrucción de su desglose.")
                            .FontSize(9).FontColor(Gris);
                        if (!string.IsNullOrWhiteSpace(datos.Notas))
                            columna.Item().Text(datos.Notas).FontSize(9).FontColor(Gris);
                    });
                });
            }
        }).GeneratePdf();
    }

    private static void ConfigurarPagina(PageDescriptor page, DatosComparativa datos, string titulo)
    {
        page.Size(PageSizes.A4);
        page.Margin(28);
        page.PageColor(Fondo);
        page.DefaultTextStyle(x => x.FontFamily("Arial").FontSize(10).FontColor(Azul));
        page.Header().PaddingBottom(14).Background(Azul).Padding(16).Column(c =>
        {
            if (datos.LogoEmpresa is { Length: > 0 })
                c.Item().Height(38).AlignLeft().Image(datos.LogoEmpresa).FitArea();
            else if (!string.IsNullOrWhiteSpace(datos.NombreEmpresa))
                c.Item().Text(datos.NombreEmpresa).Bold().FontSize(12).FontColor(Colors.White);
            c.Item().Text($"{datos.TipoSuministro.ToUpperInvariant()} · COMPARATIVA").Bold().FontSize(9).FontColor(Amarillo);
            c.Item().PaddingTop(5).Text(titulo).Bold().FontSize(20).FontColor(Colors.White);
            c.Item().PaddingTop(4).Text("Una factura. Una decisión con todos los datos.").FontSize(9).FontColor("#CBD5E1");
        });
        page.Footer().PaddingTop(8).Row(fila =>
        {
            fila.RelativeItem().Text("Estudio comparativo de energía").FontSize(8).FontColor(Gris);
            fila.AutoItem().Text(t => { t.CurrentPageNumber(); t.Span(" / "); t.TotalPages(); });
        });
    }

    private static void DatosCliente(IContainer contenedor, DatosComparativa datos, int dias)
    {
        contenedor.Background(Colors.White).Padding(12).Column(c =>
        {
            c.Spacing(4);
            c.Item().Text("DATOS DEL CLIENTE").Bold().FontSize(8).FontColor(Gris);
            c.Item().Text(Mostrar(datos.NombreCliente)).Bold().FontSize(13);
            if (!string.IsNullOrWhiteSpace(datos.DireccionCliente)) c.Item().Text(datos.DireccionCliente).FontColor(Gris);
            c.Item().Text($"CUPS {Mostrar(datos.Cups)}").FontSize(9);
            c.Item().Text($"{Mostrar(datos.TarifaActual)}   ·   {datos.FechaInicio:dd/MM/yyyy} a {datos.FechaFin:dd/MM/yyyy}   ·   {dias} días").FontSize(9).FontColor(Gris);
        });
    }

    private static void TarjetaFactura(IContainer contenedor, DatosComparativa datos, OfertaComparativa oferta, bool nueva)
    {
        var calculo = oferta.Calculo!;
        contenedor.Border(1).BorderColor(nueva ? Amarillo : "#D4DFEB").Background(Colors.White).Padding(12).Column(c =>
        {
            c.Spacing(6);
            c.Item().Background(nueva ? Amarillo : "#E1E9F3").Padding(5)
                .Text(nueva ? "TARIFA ELEGIDA" : "FACTURA ACTUAL").Bold().FontSize(8);
            var logo = nueva ? oferta.LogoEmpresa : datos.LogoCompaniaActual;
            if (logo is { Length: > 0 })
                c.Item().Height(28).AlignLeft().Image(logo).FitArea();
            c.Item().Text(Mostrar(nueva ? oferta.Empresa : datos.CompaniaActual)).Bold().FontSize(14);
            c.Item().Text(Mostrar(nueva ? oferta.NombreTarifa : datos.TarifaActual)).FontColor(Gris);
            c.Item().Text($"{calculo.Totals.TotalConsumption:N2} kWh · {calculo.Days} días").Bold().FontSize(9);
            if (nueva)
                DesgloseOferta(c, datos, calculo);
            else
                c.Item().Text("Desglose original no disponible; se utiliza el total de la factura.").FontSize(8).FontColor(Gris);
            c.Item().PaddingTop(5).LineHorizontal(1).LineColor("#D4DFEB");
            c.Item().Text("TOTAL · MISMO PERIODO").Bold().FontSize(8).FontColor(Gris);
            c.Item().Text($"{(nueva ? calculo.Totals.TotalNaturgy : calculo.Totals.TotalCurrentReal):N2} €").Bold().FontSize(23);
        });
    }

    private static void DesgloseOferta(ColumnDescriptor c, DatosComparativa datos, ResultadoCalculoComparativa calculo)
    {
        var totales = calculo.Totals;
        var fijo = datos.TipoSuministro == "Gas" ? totales.TotalFixedNaturgy : totales.TotalPowerNaturgy;
        var impuesto = datos.TipoSuministro == "Gas" ? totales.HydrocarbonTaxNaturgy : totales.ElectricityTaxNaturgy;
        var otros = totales.TaxableBaseNaturgy - fijo - totales.TotalEnergyNaturgy - impuesto;
        FilaImporte(c, datos.TipoSuministro == "Gas" ? "Término fijo" : "Potencia contratada", fijo);
        FilaImporte(c, "Energía consumida", totales.TotalEnergyNaturgy);
        FilaImporte(c, "Otros conceptos y ajustes", otros);
        FilaImporte(c, datos.TipoSuministro == "Gas" ? "Impuesto hidrocarburos" : "Impuesto eléctrico", impuesto);
        FilaImporte(c, "IVA", totales.VatNaturgy);
    }

    private static void FilaImporte(ColumnDescriptor columna, string etiqueta, decimal importe) =>
        columna.Item().Row(fila =>
        {
            fila.RelativeItem().Text(etiqueta).FontSize(9).FontColor(Gris);
            fila.AutoItem().Text($"{importe:N2} €").FontSize(9).Bold();
        });

    private static void Indicador(RowDescriptor fila, string etiqueta, decimal importe) =>
        fila.RelativeItem().Background(importe < 0 ? "#FFF0F0" : Colors.White).Padding(8).Column(c =>
        {
            c.Item().Text(etiqueta).Bold().FontSize(7);
            c.Item().PaddingTop(6).Text($"{importe:N2} €").Bold().FontSize(12).FontColor(importe < 0 ? Colors.Red.Darken2 : Azul);
        });

    private static void TablaPeriodos(IContainer contenedor, List<LineaDetalle> lineas, List<decimal?> preciosActuales, string magnitud, string unidad)
    {
        contenedor.Table(tabla =>
        {
            tabla.ColumnsDefinition(columnas =>
            {
                columnas.ConstantColumn(55);
                columnas.RelativeColumn();
                columnas.RelativeColumn();
                columnas.RelativeColumn();
            });
            tabla.Header(header =>
            {
                foreach (var texto in new[] { "Periodo", magnitud, $"Factura ({unidad})", $"Oferta ({unidad})" })
                    header.Cell().Background(Azul).Padding(6).Text(texto).FontSize(8).Bold().FontColor(Colors.White);
            });
            for (var i = 0; i < lineas.Count; i++)
            {
                var linea = lineas[i];
                var precioActual = i < preciosActuales.Count ? preciosActuales[i] : null;
                var fondo = i % 2 == 0 ? "#FFFFFF" : "#E9EFF6";
                foreach (var texto in new[] { linea.Period, linea.Quantity.ToString("N2"), precioActual?.ToString("N6") ?? "—", linea.NaturgyPrice.ToString("N6") })
                    tabla.Cell().Background(fondo).Padding(6).Text(texto).FontSize(9);
            }
        });
    }

    private static string Mostrar(string valor) => string.IsNullOrWhiteSpace(valor) ? "—" : valor;
}
