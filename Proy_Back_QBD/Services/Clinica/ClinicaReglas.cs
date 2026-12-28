using Proy_back_QBD.Models.Clinica;

namespace Proy_back_QBD.Services.Clinica
{
    /// <summary>Reglas puras de la agenda.</summary>
    public static class ClinicaReglas
    {
        public const int MaxDiasAdelante = 60;
        public const int MaxCitasAbiertas = 3;
        public static readonly int[] Duraciones = { 15, 20, 30, 40, 45, 60 };
        public static readonly TimeSpan Anticipacion = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan EdicionAtencion = TimeSpan.FromHours(24);

        private static int Min(TimeOnly t) => t.Hour * 60 + t.Minute;

        public static bool SeCruzan(TimeOnly a, int duracionA, TimeOnly b, int duracionB) =>
            Min(a) < Min(b) + duracionB && Min(b) < Min(a) + duracionA;

        /// <summary>Horas libres de un médico en un día: su horario, menos lo reservado y lo que ya pasó.</summary>
        public static List<(TimeOnly Hora, int? SedeId)> Libres(DateOnly fecha, IEnumerable<ClinicaHorario> horario, int duracion,
            IEnumerable<ClinicaCita> citas, DateTime ahora)
        {
            var ocupadas = citas.Where(c => c.Fecha == fecha && c.Estado != EstadosCita.Cancelada).ToList();
            var minimo = ahora + Anticipacion;
            var libres = new List<(TimeOnly, int?)>();
            foreach (var t in horario.Where(h => h.DiaSemana == (int)fecha.DayOfWeek).OrderBy(h => h.Desde))
                for (int m = Min(t.Desde); m + duracion <= Min(t.Hasta); m += duracion)
                {
                    var hora = new TimeOnly(m / 60, m % 60);
                    if (fecha.ToDateTime(hora) < minimo) continue;
                    if (ocupadas.Any(c => SeCruzan(hora, duracion, c.Hora, c.DuracionMin))) continue;
                    libres.Add((hora, t.SedeId));
                }
            return libres;
        }

        /// <summary>Mensaje de error del horario semanal, o null si está bien.</summary>
        public static string? ErrorHorario(IReadOnlyList<ClinicaHorario> tramos)
        {
            foreach (var t in tramos)
            {
                if (t.DiaSemana is < 0 or > 6) return "Hay un día que no es válido.";
                if (t.Hasta <= t.Desde) return "La hora de fin debe ser después de la hora de inicio.";
            }
            foreach (var dia in tramos.GroupBy(t => t.DiaSemana))
            {
                var orden = dia.OrderBy(t => t.Desde).ToList();
                for (int i = 1; i < orden.Count; i++)
                    if (orden[i].Desde < orden[i - 1].Hasta) return "Hay dos turnos del mismo día que se cruzan.";
            }
            return null;
        }
    }
}
