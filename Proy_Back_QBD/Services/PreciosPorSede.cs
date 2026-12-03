using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Models;

namespace proy_back_Qbd.Services
{
    /// <summary>
    /// Precios de la lista por sede: cada sede puede tener su propio precio (lista_precios_av_sede);
    /// si no lo tiene, vale el precio general del producto (lista_precios_av).
    /// </summary>
    public static class PreciosPorSede
    {
        /// <summary>
        /// Reemplaza en <paramref name="productos"/> los precios generales por los de la sede.
        /// Usar SOLO con entidades leídas con AsNoTracking (si no, EF guardaría el precio de la sede como general).
        /// </summary>
        public static async Task Aplicar(ApiContext ctx, IReadOnlyCollection<ListaPrecio> productos, int? sedeId)
        {
            if (sedeId is not > 0 || productos.Count == 0) return;
            var ids = productos.Select(p => p.Id).ToList();
            var propios = await ctx.ListaPreciosSede.AsNoTracking()
                .Where(x => x.SedeId == sedeId && ids.Contains(x.ListaPrecioId))
                .ToDictionaryAsync(x => x.ListaPrecioId);
            foreach (var p in productos)
            {
                if (!propios.TryGetValue(p.Id, out var s)) continue;
                p.PrecioS = s.PrecioS;
                p.PrecioA = s.PrecioA;
                p.PrecioB = s.PrecioB;
                p.PrecioC = s.PrecioC;
                p.PrecioPropioSede = true;
            }
        }

        /// <summary>Mismos precios (al céntimo).</summary>
        public static bool Iguales(decimal? a, decimal? b) =>
            a.HasValue == b.HasValue && (!a.HasValue || Math.Round(a.Value, 2) == Math.Round(b!.Value, 2));

        public static bool MismosPrecios(ListaPrecio general, decimal? s, decimal? a, decimal? b, decimal? c) =>
            Iguales(general.PrecioS, s) && Iguales(general.PrecioA, a) && Iguales(general.PrecioB, b) && Iguales(general.PrecioC, c);
    }
}
