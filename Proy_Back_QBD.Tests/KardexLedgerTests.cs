using System;
using System.Collections.Generic;
using System.Linq;
using proy_back_Qbd.Services.Kardex.Ledger;
using Xunit;

namespace Proy_Back_QBD.Tests;

public class KardexLedgerTests
{
    private static readonly DateTime Hoy = new(2026, 11, 10);

    private static LedgerParte Lote(int id, string ingreso, string vence, decimal entradas) => new()
    {
        IdCompraInsumo = id,
        FechaIngreso = DateTime.Parse(ingreso),
        FechaVencimiento = DateTime.Parse(vence),
        Entradas = entradas
    };

    private static LedgerConteo Conteo(int id, int idCompra, string fecha, decimal contado, decimal registrado = 0m) => new()
    {
        Id = id,
        IdCompraInsumo = idCompra,
        Fecha = DateTime.Parse(fecha),
        StockContado = contado,
        AjusteRegistrado = registrado
    };

    private static LedgerSalida Salida(decimal cant, string fecha, int? idCompra = null) => new()
    {
        Cantidad = cant,
        Fecha = DateTime.Parse(fecha),
        IdCompraInsumo = idCompra
    };

    [Fact]
    public void Totales_cuadran_con_la_suma_de_lotes()
    {
        var lotes = new[]
        {
            Lote(1, "2024-01-10", "2025-06-01", 2000m),   // vencido
            Lote(2, "2025-01-15", "2027-03-20", 2850m),
            Lote(3, "2025-01-15", "2028-04-22", 5000m),
        };
        var salidas = new[]
        {
            Salida(3745m, "2025-05-01", idCompra: 3),
            Salida(1792.5m, "2025-07-01"),                 // FIFO sin registro
        };

        var r = KardexLedger.Calcular(lotes, salidas, Hoy);

        Assert.Equal(r.Partes.Sum(p => p.Saldo), r.Stock);
        Assert.Equal(r.TotalEntradas - r.TotalSalidas + r.TotalAjustes - r.TotalBaja, r.Stock);
        Assert.Equal(9850m, r.TotalEntradas);
        Assert.Equal(5537.5m, r.TotalSalidas);
    }

    [Fact]
    public void Fifo_no_usa_lotes_vencidos_en_la_fecha_de_la_salida_y_la_baja_es_lo_que_queda()
    {
        var vencido = Lote(1, "2024-01-10", "2025-06-01", 2000m);
        var vigente = Lote(2, "2025-01-15", "2027-03-20", 2850m);

        var r = KardexLedger.Calcular(new[] { vencido, vigente }, new[] { Salida(1792.5m, "2025-07-01") }, Hoy);

        Assert.Equal(0m, vencido.Salidas);
        Assert.Equal(2000m, vencido.Baja);
        Assert.Equal(0m, vencido.Saldo);
        Assert.Equal(1792.5m, vigente.Salidas);
        Assert.Equal(1057.5m, vigente.Saldo);
        Assert.Equal(1057.5m, r.Stock);
    }

    [Fact]
    public void La_baja_nunca_supera_lo_que_queda_en_el_lote()
    {
        // Caso ZINC OXIDO: antes la baja venía de StockDisponible (2,000) y daba stock negativo
        var vencido = Lote(1, "2024-01-10", "2025-06-01", 2000m);
        var otro = Lote(2, "2024-02-10", "2027-06-01", 250m);

        var r = KardexLedger.Calcular(new[] { vencido, otro }, new[] { Salida(669m, "2025-01-01") }, Hoy);

        Assert.Equal(669m, vencido.Salidas);
        Assert.Equal(1331m, vencido.Baja);
        Assert.Equal(250m, r.Stock);
        Assert.True(r.Stock >= 0);
    }

    [Fact]
    public void Una_salida_se_parte_entre_lotes_y_el_exceso_queda_negativo_en_el_ultimo()
    {
        var a = Lote(1, "2025-01-01", "2028-01-01", 100m);
        var b = Lote(2, "2025-02-01", "2028-01-01", 100m);

        var r = KardexLedger.Calcular(new[] { a, b }, new[] { Salida(250m, "2025-03-01") }, Hoy);

        Assert.Equal(100m, a.Salidas);
        Assert.Equal(150m, b.Salidas);
        Assert.Equal(-50m, b.Saldo);
        Assert.Equal(-50m, r.Stock);
        Assert.Equal(250m, r.TotalSalidas);
        Assert.Equal(2, r.Salidas[0].Asignaciones.Count);
    }

    [Fact]
    public void Conteo_fisico_fija_el_saldo_en_su_fecha_y_las_salidas_posteriores_lo_descuentan()
    {
        var a = Lote(1, "2025-01-01", "2028-01-01", 1000m);
        var conteo = Conteo(10, 1, "2025-04-01", contado: 700m, registrado: 999m); // diferencia guardada errónea
        var r = KardexLedger.Calcular(new[] { a },
            new[] { Salida(200m, "2025-03-01", idCompra: 1), Salida(100m, "2025-05-01") },
            new[] { conteo }, Hoy);

        Assert.Equal(800m, conteo.StockSistema);   // 1000 - 200 antes del conteo
        Assert.Equal(-100m, conteo.Diferencia);    // se ignora la diferencia guardada (999)
        Assert.Equal(-100m, r.TotalAjustes);
        Assert.Equal(600m, a.Saldo);               // 700 contado - 100 posterior
        Assert.Equal(600m, r.Stock);
    }

    [Fact]
    public void Conteo_de_un_registro_con_varias_partes_usa_el_total_del_registro()
    {
        var compra = Lote(1, "2025-01-01", "2028-01-01", 500m);
        var ns = new LedgerParte { IdCompraInsumo = 1, IdNotaSalidaInsumo = 77, FechaIngreso = DateTime.Parse("2025-02-01"), FechaVencimiento = DateTime.Parse("2028-01-01"), Entradas = 300m };
        var conteo = Conteo(11, 1, "2025-03-01", contado: 750m);
        var r = KardexLedger.Calcular(new[] { compra, ns }, Array.Empty<LedgerSalida>(), new[] { conteo }, Hoy);

        Assert.Equal(800m, conteo.StockSistema);
        Assert.Equal(-50m, conteo.Diferencia);
        Assert.Equal(750m, r.Stock);
    }

    [Fact]
    public void Conteo_antes_del_ingreso_de_una_parte_no_la_cuenta()
    {
        var compra = Lote(1, "2025-01-01", "2028-01-01", 500m);
        var ns = new LedgerParte { IdCompraInsumo = 1, IdNotaSalidaInsumo = 77, FechaIngreso = DateTime.Parse("2025-06-01"), FechaVencimiento = DateTime.Parse("2028-01-01"), Entradas = 300m };
        var conteo = Conteo(12, 1, "2025-03-01", contado: 450m);
        var r = KardexLedger.Calcular(new[] { compra, ns }, Array.Empty<LedgerSalida>(), new[] { conteo }, Hoy);

        Assert.Equal(500m, conteo.StockSistema);
        Assert.Equal(-50m, conteo.Diferencia);
        Assert.Equal(750m, r.Stock); // 450 contado + 300 que llegaron después
    }

    // Caso real (Bisabolol, Tacna): un registro con dos ingresos por nota de salida; las salidas dejaron
    // una parte en negativo. Antes el conteo solo movía una parte y la negativa seguía restando.
    private static (LedgerParte A, LedgerParte B, LedgerConteo Conteo, LedgerResultado R) RegistroConParteNegativa(string vence)
    {
        var a = new LedgerParte { IdCompraInsumo = 1, IdNotaSalidaInsumo = 135, FechaIngreso = DateTime.Parse("2026-01-25"), FechaVencimiento = DateTime.Parse(vence), Entradas = 100m };
        var b = new LedgerParte { IdCompraInsumo = 1, IdNotaSalidaInsumo = 142, FechaIngreso = DateTime.Parse("2026-02-08"), FechaVencimiento = DateTime.Parse(vence), Entradas = 100m };
        var salidas = new[] { Salida(100m, "2026-02-01", idCompra: 1), Salida(208.2734m, "2026-03-01", idCompra: 1) };
        var conteo = new LedgerConteo { Id = 20, IdCompraInsumo = 1, IdNotaSalidaInsumo = 135, Fecha = DateTime.Parse("2026-04-01"), StockContado = 500m };
        var r = KardexLedger.Calcular(new[] { a, b }, salidas, new[] { conteo }, Hoy);
        return (a, b, conteo, r);
    }

    [Fact]
    public void Conteo_cuadra_las_partes_negativas_del_registro_y_el_saldo_es_lo_contado()
    {
        var (a, b, conteo, r) = RegistroConParteNegativa(vence: "2028-01-01");

        Assert.Equal(-108.2734m, conteo.StockSistema);
        Assert.Equal(608.2734m, conteo.Diferencia);
        Assert.Equal(500m, r.Stock);
        Assert.True(a.Saldo >= 0 && b.Saldo >= 0, "ninguna parte del registro debe quedar en negativo tras el conteo");
    }

    [Fact]
    public void Conteo_sobre_registro_vencido_con_parte_negativa_da_de_baja_lo_contado_y_saldo_cero()
    {
        var (a, b, _, r) = RegistroConParteNegativa(vence: "2026-09-07"); // vencido antes de Hoy

        Assert.Equal(500m, a.Baja + b.Baja);
        Assert.Equal(0m, r.Stock); // antes quedaba en -108.2734
    }

    // Caso real (Etoxidiglicol): un registro recibido en cuatro notas de salida y contado en 0 (o en menos de
    // lo que había). La rebaja debe repartirse entre las partes: ninguna queda negativa ni se da de baja de más.
    [Theory]
    [InlineData("2026-04-30", 0)]
    [InlineData("2026-04-30", 300)]
    [InlineData("2028-04-30", 0)]
    [InlineData("2028-04-30", 300)]
    public void Conteo_menor_reparte_la_rebaja_entre_las_partes_del_registro(string vence, int contado)
    {
        var entradas = new[] { (5, "2025-03-14", 200m), (16, "2025-04-10", 120m), (28, "2025-05-15", 500m), (116, "2025-12-22", 500m) };
        var partes = entradas.Select(e => new LedgerParte
        {
            IdCompraInsumo = 1, IdNotaSalidaInsumo = e.Item1, FechaIngreso = DateTime.Parse(e.Item2),
            FechaVencimiento = DateTime.Parse(vence), Entradas = e.Item3
        }).ToList();
        var conteo = Conteo(30, 1, "2026-11-01", contado: contado);

        var r = KardexLedger.Calcular(partes, Array.Empty<LedgerSalida>(), new[] { conteo }, Hoy);

        bool vencido = DateTime.Parse(vence) < Hoy;
        Assert.Equal(vencido ? 0m : contado, r.Stock); // antes, vencido y contado en 0 daba -1120
        Assert.Equal(vencido ? contado : 0m, r.TotalBaja);
        Assert.Equal(contado - 1320m, r.TotalAjustes);
        Assert.All(r.Partes, p => Assert.True(p.Saldo >= 0));
    }

    // Caso real (Glucomild, Tacna): el registro elegido en la fórmula ya se había contado en 0.
    [Fact]
    public void Salida_de_un_registro_sin_saldo_se_descuenta_de_otro_lote_vigente()
    {
        var elegido = Lote(1, "2026-02-13", "2026-10-30", 8000m);
        var vencido = Lote(2, "2025-01-01", "2026-01-01", 500m);
        var vigente = Lote(3, "2026-05-01", "2027-08-13", 12000m);
        var futuro = Lote(4, "2026-11-05", "2028-01-01", 1000m);
        var salida = Salida(3750m, "2026-10-01", idCompra: 1);

        var r = KardexLedger.Calcular(new[] { elegido, vencido, vigente, futuro }, new[] { salida }, new[] { Conteo(31, 1, "2026-09-28", 0m) }, Hoy);

        Assert.Equal(0m, elegido.Saldo);
        Assert.Equal(8250m, vigente.Saldo);
        Assert.Equal(1000m, futuro.Saldo);
        Assert.Equal(9250m, r.Stock);
        Assert.Equal((3, 3750m), (salida.Asignaciones.Single().Parte!.IdCompraInsumo, salida.Asignaciones.Single().Cantidad));
    }

    [Fact]
    public void Salida_de_un_registro_sin_saldo_y_sin_otro_lote_queda_negativa_en_el_registro()
    {
        var elegido = Lote(1, "2026-02-13", "2027-12-04", 100m);
        var otro = Lote(2, "2026-03-01", "2027-12-04", 30m);
        KardexLedger.Calcular(new[] { elegido, otro }, new[] { Salida(150m, "2026-10-01", idCompra: 1) }, Hoy);

        Assert.Equal(-20m, elegido.Saldo);
        Assert.Equal(0m, otro.Saldo);
    }

    [Fact]
    public void En_empaques_la_salida_sin_saldo_se_queda_en_el_registro_elegido()
    {
        var elegido = Lote(1, "2026-02-13", "2027-12-04", 100m);
        var otro = Lote(2, "2026-03-01", "2027-12-04", 500m);
        KardexLedger.Calcular(new[] { elegido, otro }, new[] { Salida(150m, "2026-10-01", idCompra: 1) }, Array.Empty<LedgerConteo>(), Hoy, excedenteAOtroLote: false);

        Assert.Equal(-50m, elegido.Saldo);
        Assert.Equal(500m, otro.Saldo);
    }

    [Fact]
    public void Conteo_sobre_lote_vencido_pasa_a_baja()
    {
        var a = Lote(1, "2024-01-01", "2025-06-01", 1000m);
        var conteo = Conteo(13, 1, "2025-08-01", contado: 400m);
        var r = KardexLedger.Calcular(new[] { a }, Array.Empty<LedgerSalida>(), new[] { conteo }, Hoy);

        Assert.Equal(400m, a.Baja);
        Assert.Equal(0m, r.Stock);
    }

    [Fact]
    public void Salidas_sin_ningun_lote_se_cuentan_igual()
    {
        var r = KardexLedger.Calcular(new List<LedgerParte>(), new[] { Salida(30m, "2025-03-01") }, Hoy);
        Assert.Equal(30m, r.SalidasSinLote);
        Assert.Equal(-30m, r.Stock);
    }
}
