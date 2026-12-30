using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Clinica;
using Proy_back_QBD.Models.AppMedico;
using Proy_back_QBD.Models.Clinica;
using Proy_back_QBD.Services.AppMedico;

namespace Proy_back_QBD.Services.Clinica
{
    /// <summary>Quién usa las rutas de profesionales: el médico o su asistente. <see cref="Cmp"/> es el del médico en ambos casos.</summary>
    public sealed record Profesional(string Cmp, bool EsAsistente, int CuentaId);

    /// <summary>Datos comunes a los servicios del módulo Clínica.</summary>
    public abstract class ClinicaBase
    {
        protected readonly ApiContext Db;
        private readonly Dictionary<string, FilaMedicoCmp?> _medicos = new();
        private Dictionary<int, string>? _sedes;

        protected ClinicaBase(ApiContext db) => Db = db;

        protected static DateTime Ahora() => EstadoTurno.AhoraLima();
        protected static DateOnly Hoy() => DateOnly.FromDateTime(Ahora());

        /// <summary>Texto limpio; error si pasa del máximo.</summary>
        protected static string? Texto(string? valor, int maximo, string campo)
        {
            var t = AppMedicoReglas.Limpiar(valor);
            if (t?.Length > maximo) throw new BadRequestException($"{campo}: máximo {maximo} caracteres.");
            return t;
        }

        protected static string Documento(string? valor)
        {
            var d = (valor ?? "").Replace(" ", "").ToUpperInvariant();
            if (!AppMedicoReglas.DocumentoValido(d))
                throw new BadRequestException("El documento debe tener entre 8 y 12 letras o números (DNI: 8 dígitos).");
            return d;
        }

        protected static string? TelefonoOpcional(string? valor)
        {
            var t = AppMedicoReglas.Limpiar(valor);
            if (t != null && !AppMedicoReglas.TelefonoValido(t)) throw new BadRequestException("El teléfono no es válido. Ejemplo: 987654321.");
            return t;
        }

        protected static string? CorreoOpcional(string? valor)
        {
            var c = AppMedicoReglas.Limpiar(valor)?.ToLowerInvariant();
            if (c != null && !AppMedicoReglas.CorreoValido(c)) throw new BadRequestException("El correo no es válido.");
            return c;
        }

        /// <summary>
        /// Con qué se identifica a un médico en la agenda: su CMP. En el directorio hay médicos sin CMP (vacío o con guiones);
        /// a esos los distingue el id de su fila.
        /// </summary>
        protected static string Clave(FilaMedicoCmp f)
        {
            var cmp = AppMedicoReglas.NormalizarCmp(f.Cmp);
            return cmp.Any(char.IsAsciiDigit) ? cmp : $"{SinCmp}{f.Id}";
        }
        private const string SinCmp = "SINCMP";

        protected async Task<FilaMedicoCmp?> Medico(string cmp)
        {
            if (_medicos.TryGetValue(cmp, out var m)) return m;
            if (cmp.StartsWith(SinCmp, StringComparison.Ordinal))
                return _medicos[cmp] = int.TryParse(cmp[SinCmp.Length..], out var fila) ? await AppMedicoConsultas.Directorio(Db, fila).FirstOrDefaultAsync() : null;
            var filas = cmp.Length == 0 ? new() : await AppMedicoConsultas.FilasDelCmp(Db, cmp).ToListAsync();
            return _medicos[cmp] = filas.Where(f => AppMedicoReglas.NormalizarCmp(f.Cmp) == cmp).OrderBy(f => f.Id).FirstOrDefault();
        }

        protected async Task<string> NombreMedico(string cmp) => (await Medico(cmp))?.Nombre?.Trim() ?? $"CMP {cmp}";

        /// <summary>Nombre de la sede; null = consultorio del médico.</summary>
        protected async Task<string> Lugar(int? sedeId)
        {
            if (sedeId == null) return "Consultorio del médico";
            _sedes ??= await Db.Sedes.AsNoTracking().ToDictionaryAsync(s => s.Id, s => (s.Nombre ?? "").Trim());
            return _sedes.TryGetValue(sedeId.Value, out var n) ? $"Sede {n}" : $"Sede {sedeId}";
        }

        /// <summary>El médico puede atender: tiene acceso activo y sigue en el directorio.</summary>
        protected async Task<bool> MedicoHabilitado(string cmp) =>
            await Db.MedicoAccesos.AsNoTracking().AnyAsync(a => a.Cmp == cmp && a.Activo) && await Medico(cmp) != null;

        /// <summary>Si QBD cobra la consulta, el paciente entra cuando completó el pago y se marcó su ingreso.</summary>
        protected static void ComprobarIngreso(ClinicaCita c)
        {
            if (c.CobroQbd && c.Ingreso == null)
                throw new BadRequestException("Falta el ingreso del paciente: QBD lo marca cuando completa su pago.");
        }

        protected static void SoloMedico(Profesional quien)
        {
            if (quien.EsAsistente) throw new BadRequestException("Solo el médico puede ver o escribir la historia clínica.");
        }

        /// <summary>El paciente es "suyo" si tiene una cita sin cancelar, una atención o una receta con el médico.</summary>
        protected IQueryable<ClinicaPaciente> PacientesDe(string cmp) => Db.ClinicaPacientes.Where(p =>
            Db.ClinicaCitas.Any(c => c.PacienteId == p.Id && c.Cmp == cmp && c.Estado != EstadosCita.Cancelada)
            || Db.ClinicaAtenciones.Any(a => a.PacienteId == p.Id && a.Cmp == cmp)
            || Db.ClinicaRecetas.Any(r => r.PacienteId == p.Id && r.Cmp == cmp));

        protected async Task<ClinicaPaciente> PacienteDe(string cmp, int pacienteId) =>
            await PacientesDe(cmp).FirstOrDefaultAsync(p => p.Id == pacienteId)
            ?? throw new NotFoundException("Ese paciente no está en tu lista. Primero regístrale una cita.");

        protected static PacienteClinicaRes APaciente(ClinicaPaciente p) => new()
        {
            Id = p.Id, Documento = p.Documento, Nombre = p.Nombre, Telefono = p.Telefono, Correo = p.Correo,
            FechaNacimiento = p.FechaNacimiento, Verificado = p.Verificado, TieneCuenta = p.ContrasenaHash != null, Activo = p.Activo,
        };

        protected async Task<List<CitaRes>> ACitas(IQueryable<ClinicaCita> query, bool paraPaciente = false)
        {
            var res = new List<CitaRes>();
            foreach (var c in await query.AsNoTracking().Include(c => c.Paciente).ToListAsync())
                res.Add(new CitaRes
                {
                    Id = c.Id, Fecha = c.Fecha, Hora = c.Hora, DuracionMin = c.DuracionMin, Estado = c.Estado, EsGeneral = c.EsGeneral,
                    Origen = c.Origen, Motivo = c.Motivo, Tipo = c.Tipo, Valor = paraPaciente ? null : c.Valor, Respuesta = c.Respuesta, SedeId = c.SedeId, Lugar = await Lugar(c.SedeId),
                    Cmp = c.Cmp, Medico = await NombreMedico(c.Cmp), Especialidad = (await Medico(c.Cmp))?.Especialidad,
                    PacienteId = c.PacienteId, Paciente = c.Paciente?.Nombre ?? "", Documento = c.Paciente?.Documento ?? "",
                    Telefono = c.Paciente?.Telefono, PacienteVerificado = c.Paciente?.Verificado ?? false,
                    CobroQbd = !paraPaciente && c.CobroQbd, Pagado = paraPaciente ? 0 : c.Pagado, Ingreso = paraPaciente ? null : c.Ingreso, Usuario = paraPaciente ? null : c.Usuario,
                });
            return res;
        }
    }
}
