using Proy_back_QBD.Models;

namespace Proy_back_QBD.Services
{
    /// <summary>Horario de un día concreto. Sin entrada o sin salida = ese día no tiene turno.</summary>
    public sealed record HorarioDia(TimeOnly? Entrada, TimeOnly? Salida, TimeOnly? Almuerzo = null, TimeOnly? Regreso = null, bool Libre = false)
    {
        public bool TieneTurno => !Libre && Entrada != null && Salida != null;

        /// <summary>Ventana del turno que empieza ese día (la salida pasa al día siguiente si cruza la medianoche).</summary>
        public (DateTime Entrada, DateTime Salida)? Turno(DateOnly dia)
        {
            if (!TieneTurno)
            {
                return null;
            }
            DateTime entrada = dia.ToDateTime(Entrada!.Value);
            DateTime salida = dia.ToDateTime(Salida!.Value);
            if (salida <= entrada)
            {
                salida = salida.AddDays(1);
            }
            return (entrada, salida);
        }
    }

    /// <summary>
    /// Horario de un usuario: fijo (el mismo todos los días) o rotativo (uno por día de la semana, con días libres).
    /// Un día sin horario propio en un horario rotativo usa el fijo.
    /// </summary>
    public sealed class HorarioSemanal
    {
        public HorarioDia Fijo { get; }
        private readonly IReadOnlyDictionary<DayOfWeek, HorarioDia> _dias;

        public HorarioSemanal(HorarioDia fijo, IReadOnlyDictionary<DayOfWeek, HorarioDia>? dias = null)
        {
            Fijo = fijo;
            _dias = dias ?? new Dictionary<DayOfWeek, HorarioDia>();
        }

        public static HorarioSemanal DeFijo(TimeOnly? entrada, TimeOnly? salida, TimeOnly? almuerzo = null, TimeOnly? regreso = null) =>
            new(new HorarioDia(entrada, salida, almuerzo, regreso));

        public static HorarioSemanal Crear(
            TimeOnly? entrada, TimeOnly? salida, TimeOnly? almuerzo, TimeOnly? regreso,
            IEnumerable<UsuarioHorarioDia>? dias) =>
            new(new HorarioDia(entrada, salida, almuerzo, regreso),
                (dias ?? Enumerable.Empty<UsuarioHorarioDia>())
                    .Where(d => d.DiaSemana >= 0 && d.DiaSemana <= 6)
                    .GroupBy(d => (DayOfWeek)d.DiaSemana)
                    .ToDictionary(g => g.Key, g =>
                    {
                        var d = g.First();
                        return new HorarioDia(d.HorarioEntrada, d.HorarioSalida, d.HorarioAlmuerzo, d.HorarioRegreso, d.Libre);
                    }));

        public bool EsRotativo => _dias.Count > 0;

        /// <summary>Hay al menos un día con turno: si no, el usuario figura "sin horario cargado".</summary>
        public bool TieneAlgunTurno =>
            Enumerable.Range(0, 7).Any(d => DelDia((DayOfWeek)d).TieneTurno);

        public HorarioDia DelDia(DayOfWeek dia) => _dias.TryGetValue(dia, out var h) ? h : Fijo;

        public HorarioDia DelDia(DateOnly dia) => DelDia(dia.DayOfWeek);

        /// <summary>Turnos que pueden estar en curso ahora: el que empieza hoy y el de ayer (por si cruza la medianoche).</summary>
        public IEnumerable<(DateOnly Dia, DateTime Entrada, DateTime Salida)> TurnosCercanos(DateTime ahoraLima)
        {
            DateOnly hoy = DateOnly.FromDateTime(ahoraLima);
            foreach (DateOnly dia in new[] { hoy, hoy.AddDays(-1) })
            {
                var turno = DelDia(dia).Turno(dia);
                if (turno != null)
                {
                    yield return (dia, turno.Value.Entrada, turno.Value.Salida);
                }
            }
        }
    }
}
