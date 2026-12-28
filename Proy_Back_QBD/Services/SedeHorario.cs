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

        /// <summary>Lee el JSON guardado; si está vacío o dañado devuelve una lista vacía.</summary>
        public static List<HorarioDiaDto> DesdeJson(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new();
            try { return JsonSerializer.Deserialize<List<HorarioDiaDto>>(json) ?? new(); }
            catch (JsonException) { return new(); }
        }
    }
}
