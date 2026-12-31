using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Dto.Clinica;
using Proy_back_QBD.Models.Clinica;
using Proy_back_QBD.Services.AppMedico;

namespace Proy_back_QBD.Services.Clinica
{
    /// <summary>Usuario del sistema que registra la cita o el pago.</summary>
    public sealed record UsuarioQbd(int Id, string? Nombre);

    // Módulo Clínica del sistema: el Asistente Clínica registra la cita de cualquier médico y paciente, cobra el adelanto
    // y el saldo, y recién entonces marca el ingreso a la consulta.
    public partial class ClinicaCitas
    {
        public const int PacientesPorPagina = 50;
        private const string OtroCobro = "Otra persona cambió el cobro de esta cita en este momento. Ábrelo de nuevo.";

        // ===================== Médicos y pacientes =====================

        /// <summary>Todos los médicos y clínicas del directorio, una vez cada uno aunque estén en varias sedes.</summary>
        public async Task<List<MedicoClinicaRes>> DirectorioMedicos()
        {
            var filas = (await AppMedicoConsultas.Directorio(Db).ToListAsync()).Where(f => !string.IsNullOrWhiteSpace(f.Nombre)).OrderBy(f => f.Id).ToList();
            var portal = (await Medicos()).ToDictionary(m => m.Cmp);
            var horarios = (await Db.ClinicaHorarios.AsNoTracking().ToListAsync()).ToLookup(h => h.Cmp);
            // Sin CMP y en varias sedes: es el mismo si coincide el nombre
            return filas.GroupBy(f => Clave(f) is var c && f.Cmp != null && c == AppMedicoReglas.NormalizarCmp(f.Cmp) ? c : AppMedicoReglas.SinTildes(f.Nombre))
                .Select(g =>
                {
                    var (f, clave) = (g.First(), Clave(g.First()));
                    var res = portal.GetValueOrDefault(clave);
                    return new MedicoClinicaRes
                    {
                        Cmp = clave, Nombre = f.Nombre!.Trim(), Especialidad = f.Especialidad, Acceso = res != null, Activa = res?.Activa ?? false,
                        Sedes = g.Where(x => x.SedeId > 0).Select(x => (int?)x.SedeId).Distinct().ToList(),
                        Tramos = horarios[clave].Count(), Asistentes = res?.Asistentes ?? 0,
                    };
                }).OrderBy(m => m.Nombre, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public async Task<PacientesSedeRes> PacientesDeSedeQbd(int sedeId, string? texto, int pagina)
        {
            var t = AppMedicoReglas.Limpiar(texto) ?? "";
            var documento = t.Any(char.IsAsciiDigit) ? t.Replace(" ", "").ToUpperInvariant() : null;
            var palabras = documento != null ? Array.Empty<string>() : AppMedicoReglas.SinTildes(t).Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(6).ToArray();
            var q = AppMedicoConsultas.Pacientes(Db, sedeId, documento, palabras, empieza: true);
            var filas = await q.Skip((Math.Clamp(pagina, 1, 10_000) - 1) * PacientesPorPagina).Take(PacientesPorPagina).ToListAsync();
            return new PacientesSedeRes(await q.CountAsync(), filas.Select(f => new PacienteSedeRes(f.Id, f.Nombre.Trim(), AppMedicoReglas.Limpiar(f.Dni), AppMedicoReglas.Limpiar(f.Telefono))).ToList());
        }

        // ===================== Registrar =====================

        /// <summary>Los de QBD y, si el médico definió los suyos, también esos.</summary>
        public async Task<List<string>> TiposQbd(string? cmp)
        {
            var normal = AppMedicoReglas.NormalizarCmp(cmp);
            var propios = await Db.ClinicaTiposCita.AsNoTracking().Where(t => t.Cmp == normal).OrderBy(t => t.Orden).Select(t => t.Nombre).ToListAsync();
            return TiposCitaQbd.Todos.Concat(propios).DistinctBy(t => t.ToUpperInvariant()).ToList();
        }

        /// <summary>Registra la cita con su importe. Queda por confirmar hasta el adelanto; si no cuesta nada, confirmada.</summary>
        public async Task<CitaRes> RegistrarQbd(CitaAgendaReq req, UsuarioQbd quien)
        {
            var cmp = AppMedicoReglas.NormalizarCmp(req.Cmp);
            if (cmp.Length == 0 || await Medico(cmp) == null) throw new BadRequestException("Elige el médico.");
            if (req.FechaNacimiento is { } f && (f > Hoy() || f.Year < 1900)) throw new BadRequestException("Revisa la fecha de nacimiento.");
            var valor = Precio(req.Valor) ?? throw new BadRequestException("Escribe el importe de la cita (0 si no se cobra).");
            var tipo = AppMedicoReglas.Limpiar(req.Tipo) ?? throw new BadRequestException("Elige el tipo de cita.");
            if (!(await TiposQbd(cmp)).Contains(tipo)) throw new BadRequestException("Elige un tipo de cita de la lista.");
            var motivo = Texto(req.Motivo, 500, "Observación");
            var duracion = req.DuracionMin ?? await Db.ClinicaAgendas.Where(a => a.Cmp == cmp).Select(a => (int?)a.DuracionMin).FirstOrDefaultAsync() ?? 30;
            if (req.PacienteSedeId is { } deSede) (req.Documento, req.Nombre, req.Telefono) = await PacienteDeSede(null, deSede);
            var p = await PacientePara(req, req.FechaNacimiento, req.Correo);
            await ValidarHora(cmp, p.Id, req.Fecha, req.Hora, duracion, req.SedeId, req.HoraEspecial);
            var ahora = Ahora();
            var cita = new ClinicaCita
            {
                Paciente = p, Cmp = cmp, SedeId = req.SedeId, Fecha = req.Fecha, Hora = req.Hora, DuracionMin = duracion,
                Estado = valor == 0 ? EstadosCita.Confirmada : EstadosCita.Reservada, Origen = OrigenesCita.Qbd, Motivo = motivo, Tipo = tipo,
                Valor = valor, CobroQbd = true, Usuario = Corto(quien.Nombre), FechaCreacion = ahora, FechaModificacion = ahora,
            };
            Db.ClinicaCitas.Add(cita);
            await GuardarCita();
            return (await ACitas(Db.ClinicaCitas.Where(c => c.Id == cita.Id))).Single();
        }

        /// <summary>Pasa la cita a otra fecha u hora con el mismo médico. Conserva el número, el importe y los pagos.</summary>
        public async Task<CitaRes> Mover(int id, MoverCitaReq req)
        {
            var c = await CitaQbd(id);
            if (!EstadosCita.Abierta(c.Estado)) throw new BadRequestException($"La cita ya está {c.Estado.ToLowerInvariant()} y no se puede cambiar de hora.");
            if (c.Ingreso != null) throw new BadRequestException("El paciente ya ingresó a la consulta: la cita no se puede cambiar de hora.");
            var duracion = req.DuracionMin ?? c.DuracionMin;
            await ValidarHora(c.Cmp, c.PacienteId, req.Fecha, req.Hora, duracion, req.SedeId, req.HoraEspecial, c.Id);
            (c.Fecha, c.Hora, c.DuracionMin, c.SedeId, c.FechaModificacion) = (req.Fecha, req.Hora, duracion, req.SedeId, Ahora());
            try { await GuardarCita(); }
            catch (DbUpdateConcurrencyException) { throw new BadRequestException(OtroCobro); }
            return (await ACitas(Db.ClinicaCitas.Where(x => x.Id == id))).Single();
        }

        // ===================== Cobro =====================

        private static string? Corto(string? nombre) => AppMedicoReglas.Limpiar(nombre) is { } n ? n[..Math.Min(n.Length, 200)] : null;

        private async Task<ClinicaCita> CitaQbd(int id) => await Db.ClinicaCitas.FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("No se encontró la cita.");

        private static PagoRes Llenar(PagoRes r, ClinicaPago p)
        {
            (r.Id, r.Fecha, r.Modalidad, r.Operacion, r.Importe) = (p.Id, p.Fecha, p.Modalidad, p.Operacion, p.Importe);
            (r.Usuario, r.Anulado, r.MotivoAnulacion) = (p.Usuario, p.Anulado, p.MotivoAnulacion);
            return r;
        }

        public async Task<CobroRes> Cobro(int id)
        {
            await CitaQbd(id);
            return new CobroRes
            {
                Cita = (await ACitas(Db.ClinicaCitas.Where(c => c.Id == id))).Single(),
                Pagos = (await Db.ClinicaPagos.AsNoTracking().Where(p => p.CitaId == id).OrderBy(p => p.Id).ToListAsync()).Select(p => Llenar(new PagoRes(), p)).ToList(),
            };
        }

        private async Task<CobroRes> GuardarCobro(ClinicaCita c)
        {
            c.FechaModificacion = Ahora();
            try { await Db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { throw new BadRequestException(OtroCobro); }
            return await Cobro(c.Id);
        }

        /// <summary>Pone o corrige el importe. Desde ahí la cita la cobra QBD (también las que llegaron por la web).</summary>
        public async Task<CobroRes> CambiarImporte(int id, ImporteReq req)
        {
            var c = await CitaQbd(id);
            if (!EstadosCita.Abierta(c.Estado) || c.Ingreso != null) throw new BadRequestException("El importe ya no se puede cambiar: la cita terminó o el paciente ya ingresó.");
            var valor = Precio(req.Valor) ?? throw new BadRequestException("Escribe el importe de la cita (0 si no se cobra).");
            if (valor < c.Pagado) throw new BadRequestException($"El paciente ya pagó S/ {c.Pagado:0.00}. Anula el pago antes de bajar el importe.");
            (c.Valor, c.CobroQbd) = (valor, true);
            if (valor == 0) c.Estado = EstadosCita.Confirmada;
            return await GuardarCobro(c);
        }

        /// <summary>Registra el adelanto o el saldo. El primer pago confirma la cita.</summary>
        public async Task<CobroRes> Pagar(int id, PagoReq req, UsuarioQbd quien)
        {
            var c = await CitaQbd(id);
            if (!EstadosCita.Abierta(c.Estado)) throw new BadRequestException($"La cita ya está {c.Estado.ToLowerInvariant()} y no se puede cobrar.");
            if (c.Valor is not { } valor) throw new BadRequestException("Primero escribe el importe de la cita.");
            var modalidad = ModalidadesPago.Todas.FirstOrDefault(m => m == req.Modalidad) ?? throw new BadRequestException("Elige cómo pagó el paciente.");
            var importe = Math.Round(req.Importe, 2);
            if (importe <= 0) throw new BadRequestException("Escribe cuánto pagó el paciente.");
            if (importe > valor - c.Pagado) throw new BadRequestException(valor == c.Pagado ? "La cita ya está pagada." : $"El saldo es S/ {valor - c.Pagado:0.00}: el pago no puede ser mayor.");
            Db.ClinicaPagos.Add(new ClinicaPago
            {
                CitaId = c.Id, Fecha = Ahora(), Modalidad = modalidad, Operacion = Texto(req.Operacion, 60, "N.º de operación"),
                Importe = importe, UsuarioId = quien.Id, Usuario = Corto(quien.Nombre),
            });
            (c.Pagado, c.CobroQbd, c.Estado) = (c.Pagado + importe, true, EstadosCita.Confirmada);
            return await GuardarCobro(c);
        }

        /// <summary>Anula un pago mal registrado o devuelto. Queda en el historial y sale de los totales de caja.</summary>
        public async Task<CobroRes> AnularPago(int pagoId, MotivoReq req, UsuarioQbd quien)
        {
            var p = await Db.ClinicaPagos.FirstOrDefaultAsync(x => x.Id == pagoId) ?? throw new NotFoundException("No se encontró el pago.");
            if (p.Anulado) throw new BadRequestException("Ese pago ya está anulado.");
            var motivo = Texto(req.Motivo, 300, "Motivo") ?? throw new BadRequestException("Escribe por qué se anula el pago.");
            var c = await CitaQbd(p.CitaId);
            (p.Anulado, p.MotivoAnulacion, p.AnuladoPor, p.FechaAnulacion) = (true, motivo, Corto(quien.Nombre), Ahora());
            c.Pagado -= p.Importe;
            return await GuardarCobro(c);
        }

        /// <summary>El paciente entra a la consulta: solo el día de la cita (o después) y con todo pagado.</summary>
        public async Task<CitaRes> Ingresar(int id)
        {
            var c = await CitaQbd(id);
            if (!EstadosCita.Abierta(c.Estado)) throw new BadRequestException($"La cita ya está {c.Estado.ToLowerInvariant()}.");
            if (c.Ingreso != null) throw new BadRequestException("El paciente ya ingresó a la consulta.");
            if (c.Valor is not { } valor) throw new BadRequestException("Primero escribe el importe de la cita y cobra el adelanto.");
            if (c.Pagado < valor) throw new BadRequestException(c.Pagado == 0 ? "Falta cobrar el adelanto y completar el pago." : $"Falta pagar S/ {valor - c.Pagado:0.00} para ingresar a la consulta.");
            if (c.Fecha > Hoy()) throw new BadRequestException("La cita todavía no es hoy.");
            (c.Ingreso, c.CobroQbd, c.Estado) = (Ahora(), true, EstadosCita.Confirmada);
            return (await GuardarCobro(c)).Cita;
        }

        // ===================== Caja =====================

        /// <summary>Pagos por fecha de pago, incluidos los anulados (marcados).</summary>
        public async Task<List<MovimientoCajaRes>> Caja(DateOnly? desde, DateOnly? hasta)
        {
            var d = desde ?? Hoy();
            var h = hasta ?? d;
            if (h < d || h.DayNumber - d.DayNumber > 366) throw new BadRequestException("Elige un rango de hasta un año.");
            var (inicio, fin) = (d.ToDateTime(TimeOnly.MinValue), h.AddDays(1).ToDateTime(TimeOnly.MinValue));
            var res = new List<MovimientoCajaRes>();
            foreach (var p in await Db.ClinicaPagos.AsNoTracking().Include(p => p.Cita!.Paciente).Where(p => p.Fecha >= inicio && p.Fecha < fin).OrderBy(p => p.Id).ToListAsync())
                res.Add((MovimientoCajaRes)Llenar(new MovimientoCajaRes
                {
                    CitaId = p.CitaId, FechaCita = p.Cita!.Fecha, HoraCita = p.Cita.Hora, TipoCita = p.Cita.Tipo,
                    Documento = p.Cita.Paciente?.Documento ?? "", Paciente = p.Cita.Paciente?.Nombre ?? "", Medico = await NombreMedico(p.Cita.Cmp),
                }, p));
            return res;
        }
    }
}
