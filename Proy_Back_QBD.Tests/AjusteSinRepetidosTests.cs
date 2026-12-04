using proy_back_Qbd.Exceptions;
using proy_back_Qbd.Models.Ajuste.request;
using proy_back_Qbd.Models.Ajuste.response;
using Proy_back_QBD.Service.AjusteService;
using Xunit;

namespace Proy_Back_QBD.Tests
{
    /// <summary>Un REG sale una sola vez en la lista de ajustes y se guarda un solo ajuste por registro.</summary>
    public class AjusteSinRepetidosTests
    {
        private static TablaAjustesRes Fila(string reg, decimal saldo) =>
            new() { Codigo = "PI-QbD-0103", Registro = reg, Descripcion = "B- 2 CREMA SUAVE", Lote = "PI-26022401", Saldo = saldo };

        [Fact]
        public void Lista_ElMismoRegistro_SaleUnaSolaVez_ConSuSaldo()
        {
            var filas = new List<TablaAjustesRes> { Fila("PIA336", 0), Fila("PIA336", 120), Fila("PIA336", 0), Fila("pia336 ", 0), Fila("PIA471", 5) };

            var res = AjusteService.SinRepetidos(filas);

            Assert.Equal(2, res.Count);
            Assert.Equal(120, res.Single(r => r.Registro == "PIA336").Saldo);
        }

        [Fact]
        public void Guardar_FilasIguales_SeGuardanUnaVez()
        {
            var lista = new List<CrearAjustes>
            {
                new() { IdCompraFamilia = 7, StockNuevo = 10 },
                new() { IdCompraFamilia = 7, StockNuevo = 10 },
                new() { IdCompraFamilia = 8, StockNuevo = 3 },
            };

            Assert.Equal(2, AjusteService.UnoPorRegistro(lista).Count);
        }

        [Fact]
        public void Guardar_MismoRegistroConConteosDistintos_SeRechaza()
        {
            var lista = new List<CrearAjustes>
            {
                new() { IdCompraFamilia = 7, StockNuevo = 10 },
                new() { IdCompraFamilia = 7, StockNuevo = 4 },
            };

            Assert.Throws<BadRequestException>(() => AjusteService.UnoPorRegistro(lista));
        }
    }
}
