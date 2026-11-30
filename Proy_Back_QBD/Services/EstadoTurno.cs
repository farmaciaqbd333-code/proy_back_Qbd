using Proy_back_QBD.Security;

namespace Proy_back_QBD.Services
{
    /// <summary>
    /// Estado que se muestra en "Control de Usuarios", calculado en vivo:
    /// <list type="bullet">
    /// <item>BAJA: dado de baja a mano (<c>usuarios.estado = false</c>). Manda sobre todo y es lo único que impide iniciar sesión.</item>
    /// <item>ACTIVO: está en su turno, de la hora de entrada − 30 min a la de salida + 30 min, y ese día marcó su ENTRADA.
    /// El administrador siempre sale activo.</item>
    /// <item>INACTIVO: fuera de esa ventana, sin entrada marcada o sin horario.</item>
    /// </list>
    /// Las horas son de Lima (UTC−5, sin horario de verano).
    /// Con horario rotativo (<see cref="HorarioSemanal"/>) cada turno usa el horario del día de la semana
    /// en que empieza; un día libre no tiene turno (motivo "día libre").
    /// </summary>
    public static class EstadoTurno
    {
        public const string Activo = "ACTIVO";
        public const string Inactivo = "INACTIVO";
        public const string Baja = "BAJA";

        public static readonly TimeSpan Margen = TimeSpan.FromMinutes(30);

        /// <summary>Desfase de Lima respecto a UTC, el mismo que usan las consultas de asistencias.</summary>
        public static readonly TimeSpan DesfaseLima = TimeSpan.FromHours(-5);

        public static DateTime AhoraLima() => DateTime.UtcNow.Add(DesfaseLima);

        /// <summary>
        /// Pasa una fecha de la base a hora de Lima según cómo llega:
        /// - Utc: se le restan 5 h.
        /// - Local: se convierte desde la zona del servidor (en producción ya es Lima: TZ=America/Lima).
        /// - Unspecified: ya está en hora de Lima (así la entrega Npgsql en este servidor).
        /// fecha_creacion de asistencias llega en hora de Lima: igual que hora_marcada.
        /// </summary>
        public static DateTime ALima(DateTime fecha) => fecha.Kind switch
        {
            DateTimeKind.Utc => DateTime.SpecifyKind(fecha.Add(DesfaseLima), DateTimeKind.Unspecified),
            DateTimeKind.Local => DateTime.SpecifyKind(fecha.ToUniversalTime().Add(DesfaseLima), DateTimeKind.Unspecified),
            _ => fecha
        };

        /// <summary>Día de Lima en que se registró una marca.</summary>
        public static DateOnly DiaLima(DateTime fechaCreacion) => DateOnly.FromDateTime(ALima(fechaCreacion));

        /// <summary>
        /// Desde cuándo traer marcas para el turno de hoy y el de ayer: inicio de anteayer en Lima,
        /// como instante UTC (así Npgsql lo compara bien venga la columna como venga).
        /// </summary>
        public static DateTime DesdeParaConsulta(DateTime ahoraLima) =>
            DateTime.SpecifyKind(ahoraLima.Date.AddDays(-2) - DesfaseLima, DateTimeKind.Utc);

        /// <summary>
        /// Puede iniciar sesión: el administrador siempre; los demás solo de su entrada − 30 min
        /// a su salida + 30 min (turno de hoy o el de ayer si cruza la medianoche). Sin horario, no.
        /// </summary>
        public static bool PuedeIngresar(int? tipoId, TimeOnly? horarioEntrada, TimeOnly? horarioSalida, DateTime ahoraLima) =>
            PuedeIngresar(tipoId, HorarioSemanal.DeFijo(horarioEntrada, horarioSalida), ahoraLima);

        /// <summary>Igual, con el horario del día que corresponde (horario rotativo y días libres).</summary>
        public static bool PuedeIngresar(int? tipoId, HorarioSemanal horario, DateTime ahoraLima)
        {
            if (tipoId == Roles.Admin)
            {
                return true;
            }
            return EnVentanaDeTurno(horario, ahoraLima);
        }

        /// <summary>Ahora está entre la entrada − 30 min y la salida + 30 min del turno de hoy o del de ayer.</summary>
        private static bool EnVentanaDeTurno(HorarioSemanal horario, DateTime ahoraLima, IReadOnlyCollection<DateOnly>? soloDias = null) =>
            horario.TurnosCercanos(ahoraLima).Any(t =>
                (soloDias == null || soloDias.Contains(t.Dia)) &&
                ahoraLima >= t.Entrada - Margen && ahoraLima <= t.Salida + Margen);

        /// <summary>
        /// Mensaje para quien no puede ingresar ahora (null si puede): sin horario, día libre
        /// o la ventana de ingreso de hoy. <paramref name="sesionAbierta"/>: ya estaba dentro y se le cierra la sesión.
        /// </summary>
        public static string? MotivoSinIngreso(int? tipoId, HorarioSemanal horario, DateTime ahoraLima, bool sesionAbierta = false)
        {
            if (PuedeIngresar(tipoId, horario, ahoraLima))
            {
                return null;
            }
            if (!horario.TieneAlgunTurno)
            {
                return sesionAbierta
                    ? "Tu usuario no tiene horario cargado: se cerró tu sesión."
                    : "Tu usuario no tiene horario cargado: no puedes ingresar. Pide al administrador que registre tu horario.";
            }
            HorarioDia hoy = horario.DelDia(DateOnly.FromDateTime(ahoraLima));
            if (!hoy.TieneTurno)
            {
                return sesionAbierta
                    ? "Hoy es tu día libre: se cerró tu sesión."
                    : "Hoy es tu día libre según tu horario: no puedes ingresar.";
            }
            string desde = hoy.Entrada!.Value.Add(-Margen).ToString("HH:mm");
            string hasta = hoy.Salida!.Value.Add(Margen).ToString("HH:mm");
            return sesionAbierta
                ? $"Terminó tu horario de ingreso ({desde} a {hasta}): se cerró tu sesión."
                : $"Fuera de tu horario: hoy solo puedes ingresar de {desde} a {hasta} (30 min antes de tu entrada y 30 min después de tu salida).";
        }

        // ===== Asistencia del día (columna ASISTENCIA de Control de Usuarios) =====
        public const string Trabajando = "TRABAJANDO";
        public const string Salio = "SALIO";
        public const string SinMarcar = "SIN_MARCAR";

        /// <summary>Una entrada de hace más de esto ya no cuenta como turno en curso.</summary>
        public static readonly TimeSpan VigenciaEntrada = TimeSpan.FromHours(20);

        public sealed record AsistenciaDelDia(string Estado, DateTime? Entrada, DateTime? Salida);

        /// <summary>
        /// TRABAJANDO: marcó su entrada (en las últimas 20 h) y todavía no su salida.
        /// SALIO: después de esa entrada marcó su salida. SIN_MARCAR: no tiene entrada reciente.
        /// Las horas van en hora de Lima.
        /// </summary>
        public static AsistenciaDelDia AsistenciaHoy(
            IEnumerable<DateTime> entradasLima,
            IEnumerable<DateTime> salidasLima,
            DateTime ahoraLima)
        {
            DateTime? entrada = entradasLima
                .Where(e => e <= ahoraLima && ahoraLima - e <= VigenciaEntrada)
                .DefaultIfEmpty()
                .Max();
            if (entrada == null || entrada == default(DateTime))
            {
                return new AsistenciaDelDia(SinMarcar, null, null);
            }
            DateTime? salida = salidasLima
                .Where(s => s >= entrada && s <= ahoraLima)
                .DefaultIfEmpty()
                .Max();
            return salida == null || salida == default(DateTime)
                ? new AsistenciaDelDia(Trabajando, entrada, null)
                : new AsistenciaDelDia(Salio, entrada, salida);
        }

        public const string MotivoSinHorario = "sin horario cargado";
        public const string MotivoSinEntrada = "sin entrada hoy";
        public const string MotivoFueraDeHorario = "fuera de horario";
        public const string MotivoDiaLibre = "día libre";

        /// <summary>
        /// Por qué un usuario sale INACTIVO (null si está ACTIVO o de BAJA):
        /// sin horario cargado, sin entrada marcada (hoy ni ayer) o fuera de su horario.
        /// </summary>
        public static string? Motivo(
            bool estadoManual,
            int? tipoId,
            TimeOnly? horarioEntrada,
            TimeOnly? horarioSalida,
            IReadOnlyCollection<DateOnly> diasConEntrada,
            DateTime ahoraLima) =>
            Motivo(estadoManual, tipoId, HorarioSemanal.DeFijo(horarioEntrada, horarioSalida), diasConEntrada, ahoraLima);

        /// <summary>
        /// Igual, con el horario del día que corresponde. Hoy sin turno (y sin turno de ayer en curso): "día libre".
        /// </summary>
        public static string? Motivo(
            bool estadoManual,
            int? tipoId,
            HorarioSemanal horario,
            IReadOnlyCollection<DateOnly> diasConEntrada,
            DateTime ahoraLima)
        {
            if (Calcular(estadoManual, tipoId, horario, diasConEntrada, ahoraLima) != Inactivo)
            {
                return null;
            }
            if (!horario.TieneAlgunTurno)
            {
                return MotivoSinHorario;
            }
            DateOnly hoy = DateOnly.FromDateTime(ahoraLima);
            if (!horario.DelDia(hoy).TieneTurno && !EnVentanaDeTurno(horario, ahoraLima))
            {
                return MotivoDiaLibre;
            }
            return diasConEntrada.Contains(hoy) || diasConEntrada.Contains(hoy.AddDays(-1))
                ? MotivoFueraDeHorario
                : MotivoSinEntrada;
        }

        /// <param name="estadoManual">Columna usuarios.estado: false = dado de baja.</param>
        /// <param name="diasConEntrada">Días (de Lima) en que el usuario marcó su entrada.</param>
        /// <param name="ahoraLima">Fecha y hora actual en Lima.</param>
        public static string Calcular(
            bool estadoManual,
            int? tipoId,
            TimeOnly? horarioEntrada,
            TimeOnly? horarioSalida,
            IReadOnlyCollection<DateOnly> diasConEntrada,
            DateTime ahoraLima) =>
            Calcular(estadoManual, tipoId, HorarioSemanal.DeFijo(horarioEntrada, horarioSalida), diasConEntrada, ahoraLima);

        /// <summary>
        /// Igual, con el horario del día en que empezó cada turno: el turno de hoy usa el horario de hoy
        /// y el de ayer (si cruza la medianoche) el de ayer. Un día libre no tiene turno.
        /// </summary>
        public static string Calcular(
            bool estadoManual,
            int? tipoId,
            HorarioSemanal horario,
            IReadOnlyCollection<DateOnly> diasConEntrada,
            DateTime ahoraLima)
        {
            if (!estadoManual)
            {
                return Baja;
            }
            if (tipoId == Roles.Admin)
            {
                return Activo;
            }
            // Cuenta el turno (de hoy o de ayer) en cuyo día marcó su entrada
            return diasConEntrada.Count > 0 && EnVentanaDeTurno(horario, ahoraLima, diasConEntrada)
                ? Activo
                : Inactivo;
        }
    }
}
