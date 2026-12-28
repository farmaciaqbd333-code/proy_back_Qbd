using System.Text.Json;
using Proy_back_QBD.Dto.Request;

namespace Proy_back_QBD.Services
{
    /// <summary>
    /// Horario de atención de una sede: un horario por día de la semana, guardado como JSON en sedes.horario.
    /// Es informativo: no afecta al turno ni al inicio de sesión de los usuarios.
    /// </summary>
    public static class SedeHorario
    {
        /// <summary>Valida los días (mismas reglas que el horario de usuarios) y los pasa a JSON; sin días = null.</summary>
        public static string? AJson(List<HorarioDiaDto>? dias)
        {
            if (dias == null || dias.Count == 0) return null;
            var validos = UserService.HorariosDiaDesde(dias).Select(d => new HorarioDiaDto
            {
                DiaSemana = d.DiaSemana,
                Libre = d.Libre,
                HorarioEntrada = d.HorarioEntrada,
                HorarioSalida = d.HorarioSalida,
                HorarioAlmuerzo = d.HorarioAlmuerzo,
                HorarioRegreso = d.HorarioRegreso,
            });
            return JsonSerializer.Serialize(validos);
        }

        private static readonly string[] NombresDia = { "Domingo", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado" };

        /// <summary>Texto para el público, juntando los días seguidos iguales: "Lunes a sábado: 09:00 a 19:00", "Domingo: cerrado".</summary>
        public static List<string> Resumen(List<HorarioDiaDto> dias)
        {
            var grupos = new List<(string Desde, string Hasta, string Texto)>();
            foreach (var d in dias.OrderBy(d => (d.DiaSemana + 6) % 7)) // de lunes a domingo
            {
                string nombre = NombresDia[d.DiaSemana];
                string texto = d.Libre ? "cerrado"
                    : d.HorarioAlmuerzo != null && d.HorarioRegreso != null
                        ? $"{d.HorarioEntrada:HH\\:mm} a {d.HorarioAlmuerzo:HH\\:mm} y {d.HorarioRegreso:HH\\:mm} a {d.HorarioSalida:HH\\:mm}"
                        : $"{d.HorarioEntrada:HH\\:mm} a {d.HorarioSalida:HH\\:mm}";
                if (grupos.Count > 0 && grupos[^1].Texto == texto)
                    grupos[^1] = (grupos[^1].Desde, nombre, texto);
                else
                    grupos.Add((nombre, nombre, texto));
            }
            return grupos.Select(g => g.Desde == g.Hasta ? $"{g.Desde}: {g.Texto}" : $"{g.Desde} a {g.Hasta.ToLowerInvariant()}: {g.Texto}").ToList();
        }

        /// <summary>Lee el JSON guardado; si está vacío o dañado devuelve una lista vacía.</summary>
        public static List<HorarioDiaDto> DesdeJson(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new();
            try { return JsonSerializer.Deserialize<List<HorarioDiaDto>>(json) ?? new(); }
            catch (JsonException) { return new(); }
        }
    }
}
