using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Clinica;
using Proy_back_QBD.Models.Clinica;
using Proy_back_QBD.Services.AppMedico;

namespace Proy_back_QBD.Services.Clinica
{
    /// <summary>Horario de atención de los médicos y citas.</summary>
    public partial class ClinicaCitas : ClinicaBase
    {
        private const string HoraOcupada = "Esa hora ya no está disponible. Elige otra.";

        public ClinicaCitas(ApiContext db) : base(db) { }

        // ===================== Horario =====================

        /// <param name="conInicial">El consultorio trabaja con un horario inicial hasta que guarde el suyo.</param>
        public async Task<AgendaDto> Agenda(string cmp, bool conInicial = false)
        {
            var a = await Db.ClinicaAgendas.AsNoTracking().FirstOrDefaultAsync(x => x.Cmp == cmp);
            var hoy = Hoy();
            return new AgendaDto
            {
                Activa = a?.Activa ?? false,
                DuracionMin = a?.DuracionMin ?? 30,
                PorDefecto = a == null,
                Tipos = await Tipos(cmp),
                Horario = (a == null && conInicial ? ClinicaReglas.HorarioInicial(cmp) : await Db.ClinicaHorarios.AsNoTracking().Where(h => h.Cmp == cmp).ToListAsync())
                    .OrderBy(h => h.DiaSemana).ThenBy(h => h.Desde)
                    .Select(h => new HorarioTramoDto { DiaSemana = h.DiaSemana, Desde = h.Desde, Hasta = h.Hasta, SedeId = h.SedeId }).ToList(),
                Bloqueos = await Db.ClinicaBloqueos.AsNoTracking().Where(b => b.Cmp == cmp && b.Fecha >= hoy).OrderBy(b => b.Fecha).Select(b => b.Fecha).ToListAsync(),
            };
        }

        /// <summary>Reemplaza el horario. Las citas ya reservadas no se tocan.</summary>
        /// <param name="personal">QBD pone el horario de cualquier médico del directorio; las reservas web sí necesitan acceso al portal.</param>
        public async Task<AgendaDto> GuardarAgenda(string cmp, AgendaDto req, bool personal = false)
        {
            if (personal && await Medico(cmp) == null) throw new NotFoundException("No se encontró el médico en el directorio.");
            if ((!personal || req.Activa) && !await MedicoHabilitado(cmp)) throw new BadRequestException("El médico no tiene acceso activo al portal.");
            if (!ClinicaReglas.Duraciones.Contains(req.DuracionMin))
                throw new BadRequestException($"La duración debe ser {string.Join(", ", ClinicaReglas.Duraciones)} minutos.");
            var tramos = (req.Horario ?? new()).Select(t => new ClinicaHorario { Cmp = cmp, DiaSemana = t.DiaSemana, Desde = t.Desde, Hasta = t.Hasta, SedeId = t.SedeId }).ToList();
            if (tramos.Count > 42) throw new BadRequestException("El horario tiene demasiados turnos.");
            if (ClinicaReglas.ErrorHorario(tramos) is { } error) throw new BadRequestException(error);
            var sedes = tramos.Where(t => t.SedeId != null).Select(t => t.SedeId!.Value).Distinct().ToList();
            if (await Db.Sedes.CountAsync(s => sedes.Contains(s.Id)) != sedes.Count) throw new BadRequestException("Elige una sede válida.");
            if (req.Activa && tramos.Count == 0) throw new BadRequestException("Para recibir reservas agrega al menos un turno de atención.");

            var a = await Db.ClinicaAgendas.FirstOrDefaultAsync(x => x.Cmp == cmp);
            if (a == null) Db.ClinicaAgendas.Add(a = new ClinicaAgenda { Cmp = cmp });
            a.Activa = req.Activa;
            a.DuracionMin = req.DuracionMin;
            a.FechaModificacion = Ahora();
            Db.ClinicaHorarios.RemoveRange(await Db.ClinicaHorarios.Where(h => h.Cmp == cmp).ToListAsync());
            Db.ClinicaHorarios.AddRange(tramos);
            var hoy = Hoy();
            var dias = (req.Bloqueos ?? new()).Where(f => f >= hoy).Distinct().Take(200).ToList();
            var previos = await Db.ClinicaBloqueos.Where(b => b.Cmp == cmp).ToListAsync();
            Db.ClinicaBloqueos.RemoveRange(previos.Where(b => !dias.Contains(b.Fecha)));
            Db.ClinicaBloqueos.AddRange(dias.Where(f => previos.All(b => b.Fecha != f)).Select(f => new ClinicaBloqueo { Cmp = cmp, Fecha = f }));
            await Db.SaveChangesAsync();
            return await Agenda(cmp);
        }

        /// <summary>Bloquea o abre un día completo. Las citas ya reservadas se mantienen.</summary>
        public async Task<AgendaDto> Bloquear(string cmp, BloqueoReq req)
        {
            if (req.Fecha < Hoy()) throw new BadRequestException("Ese día ya pasó.");
            if (req.Fecha > Hoy().AddYears(2)) throw new BadRequestException("Elige una fecha más cercana.");
            var b = await Db.ClinicaBloqueos.FirstOrDefaultAsync(x => x.Cmp == cmp && x.Fecha == req.Fecha);
            if (req.Bloquear && b == null) Db.ClinicaBloqueos.Add(new ClinicaBloqueo { Cmp = cmp, Fecha = req.Fecha });
            if (!req.Bloquear && b != null) Db.ClinicaBloqueos.Remove(b);
            await Db.SaveChangesAsync();
            return await Agenda(cmp, conInicial: true);
        }

        /// <summary>Médicos que reciben reservas por la web.</summary>
        public async Task<List<MedicoClinicaRes>> MedicosPublicos()
        {
            var res = await Medicos(soloPublicos: true);
            foreach (var m in res) (m.Activa, m.Tramos) = (true, 0);
            return res;
        }

        /// <summary>Médicos con acceso activo al portal (para el personal), o solo los que reciben reservas.</summary>
        public async Task<List<MedicoClinicaRes>> Medicos(bool soloPublicos = false)
        {
            var agendas = await Db.ClinicaAgendas.AsNoTracking().ToDictionaryAsync(a => a.Cmp);
            var horarios = (await Db.ClinicaHorarios.AsNoTracking().ToListAsync()).ToLookup(h => h.Cmp);
            var asistentes = soloPublicos ? new() : await Db.ClinicaAsistentes.Where(a => a.Activo).GroupBy(a => a.Cmp)
                .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            var accesos = await Db.MedicoAccesos.AsNoTracking().Where(a => a.Activo).ToListAsync();
            var res = new List<MedicoClinicaRes>();
            foreach (var acceso in accesos)
            {
                var activa = agendas.TryGetValue(acceso.Cmp, out var ag) && ag.Activa && horarios[acceso.Cmp].Any();
                if ((soloPublicos && !activa) || await Medico(acceso.Cmp) is not { } m) continue;
                res.Add(new MedicoClinicaRes
                {
                    Cmp = acceso.Cmp, Nombre = (m.Nombre ?? "").Trim(), Especialidad = m.Especialidad, FotoUrl = acceso.FotoUrl,
                    Presentacion = acceso.Presentacion, Consultorio = acceso.Consultorio, Activa = activa,
                    Sedes = horarios[acceso.Cmp].Select(h => h.SedeId).Distinct().ToList(),
                    Tramos = horarios[acceso.Cmp].Count(), Asistentes = asistentes.GetValueOrDefault(acceso.Cmp),
                });
            }
            return res.OrderBy(m => m.Nombre).ToList();
        }

        // ===================== Horas libres =====================

        /// <summary>Horas libres por médico y día. <paramref name="soloPublicos"/>: solo agendas abiertas a reservas web.</summary>
        private async Task<Dictionary<string, Dictionary<DateOnly, List<(TimeOnly Hora, int? SedeId)>>>> Libres(string? cmp, DateOnly desde, DateOnly hasta, bool soloPublicos, bool conInicial = false)
        {
            var cmps = cmp != null && !soloPublicos ? new List<string> { cmp }
                : (await MedicosPublicos()).Select(m => m.Cmp).Where(c => cmp == null || c == cmp).ToList();
            var duraciones = await Db.ClinicaAgendas.AsNoTracking().Where(a => cmps.Contains(a.Cmp)).ToDictionaryAsync(a => a.Cmp, a => a.DuracionMin);
            var horarios = (await Db.ClinicaHorarios.AsNoTracking().Where(h => cmps.Contains(h.Cmp)).ToListAsync())
                .Concat(conInicial ? cmps.Where(c => !duraciones.ContainsKey(c)).SelectMany(ClinicaReglas.HorarioInicial) : Enumerable.Empty<ClinicaHorario>()).ToLookup(h => h.Cmp);
            var bloqueos = (await Db.ClinicaBloqueos.AsNoTracking().Where(b => cmps.Contains(b.Cmp) && b.Fecha >= desde && b.Fecha <= hasta).ToListAsync())
                .Select(b => (b.Cmp, b.Fecha)).ToHashSet();
            var citas = (await Db.ClinicaCitas.AsNoTracking().Where(c => cmps.Contains(c.Cmp) && c.Fecha >= desde && c.Fecha <= hasta).ToListAsync()).ToLookup(c => c.Cmp);
            var ahora = Ahora();
            var res = new Dictionary<string, Dictionary<DateOnly, List<(TimeOnly, int?)>>>();
            foreach (var c in cmps)
            {
                var dias = res[c] = new();
                for (var f = desde; f <= hasta; f = f.AddDays(1))
                    if (!bloqueos.Contains((c, f)))
                        dias[f] = ClinicaReglas.Libres(f, horarios[c], duraciones.GetValueOrDefault(c, 30), citas[c], ahora);
            }
            return res;
        }

        private static (DateOnly Desde, DateOnly Hasta) Rango(DateOnly? desde, int dias)
        {
            var hoy = Hoy();
            var inicio = desde is { } d && d > hoy ? d : hoy;
            var tope = hoy.AddDays(ClinicaReglas.MaxDiasAdelante);
            var fin = inicio.AddDays(Math.Clamp(dias, 1, 31) - 1);
            return (inicio, fin < tope ? fin : tope);
        }

        /// <summary>Días con horas libres. Sin médico: las de todos (consulta general).</summary>
        public async Task<List<DiaLibreRes>> Horas(string? cmp, int? sedeId, DateOnly? desde, int dias, bool soloPublicos, bool conInicial = false)
        {
            var normal = AppMedicoReglas.NormalizarCmp(cmp);
            var (d, h) = Rango(desde, dias);
            var libres = await Libres(normal.Length == 0 ? null : normal, d, h, soloPublicos, conInicial);
            var res = new List<DiaLibreRes>();
            for (var f = d; f <= h; f = f.AddDays(1))
            {
                var dia = new DiaLibreRes { Fecha = f };
                var fecha = f;
                foreach (var (hora, sede) in libres.Values.SelectMany(x => x.GetValueOrDefault(fecha) ?? new())
                             .Where(x => sedeId == null || x.SedeId == sedeId).Distinct().OrderBy(x => x.Hora).ThenBy(x => x.SedeId))
                    dia.Horas.Add(new HoraLibreRes { Hora = hora, SedeId = sede, Lugar = await Lugar(sede) });
                if (dia.Horas.Count > 0) res.Add(dia);
            }
            return res;
        }

        // ===================== Reservar =====================

        public async Task<CitaRes> Reservar(ClinicaPaciente p, CitaCrearReq req)
        {
            var hoy = Hoy();
            if (await Db.ClinicaCitas.CountAsync(c => c.PacienteId == p.Id && c.Fecha >= hoy
                    && (c.Estado == EstadosCita.Reservada || c.Estado == EstadosCita.Confirmada)) >= ClinicaReglas.MaxCitasAbiertas)
                throw new BadRequestException($"Ya tienes {ClinicaReglas.MaxCitasAbiertas} citas pendientes. Cancela una para reservar otra.");
            return await Crear(p, req, OrigenesCita.Paciente, soloPublicos: true);
        }

        /// <summary>
        /// Reserva sin iniciar sesión. Como cualquiera puede escribir un documento ajeno: una sola cita pendiente por documento,
        /// no cambia los datos ya registrados, no revela nada del paciente y el consultorio debe confirmarla.
        /// </summary>
        public async Task<CitaSinCuentaRes> ReservarSinCuenta(CitaSinCuentaReq req)
        {
            var doc = Documento(req.Documento);
            var nombre = (Texto(req.Nombre, 200, "Nombre") ?? throw new BadRequestException("Escribe tu nombre completo.")).ToUpperInvariant();
            var telefono = TelefonoOpcional(req.Telefono) ?? throw new BadRequestException("Escribe tu celular: lo usamos para confirmar tu cita.");
            if (!req.Acepta) throw new BadRequestException("Para reservar debes aceptar el uso de tus datos.");

            var hoy = Hoy();
            var p = await Db.ClinicaPacientes.FirstOrDefaultAsync(x => x.Documento == doc);
            if (p?.ContrasenaHash != null) throw new BadRequestException("Ese documento ya tiene una cuenta. Inicia sesión para reservar.");
            var abiertas = Db.ClinicaCitas.Where(c => c.Fecha >= hoy && (c.Estado == EstadosCita.Reservada || c.Estado == EstadosCita.Confirmada));
            if (p is { Activo: false }
                || (p != null && await abiertas.AnyAsync(c => c.PacienteId == p.Id))
                || await abiertas.CountAsync(c => c.Origen == OrigenesCita.SinCuenta && c.Paciente!.Telefono == telefono) >= ClinicaReglas.MaxCitasAbiertas)
                throw new BadRequestException("No pudimos reservar con esos datos. Si ya tienes una cita pendiente, escríbenos para cambiarla.");

            if (p == null)
            {
                p = new ClinicaPaciente { Documento = doc, Nombre = nombre, Telefono = telefono, FechaCreacion = Ahora(), FechaConsentimiento = Ahora() };
                Db.ClinicaPacientes.Add(p);
            }
            else if (p.Nombre != nombre || p.Telefono != telefono)
            {
                // Ya estaba registrado con otros datos: el consultorio ve los dos y decide
                var nota = $"[Reservó en la web: {nombre}, cel. {telefono}] {req.Motivo}".Trim();
                req.Motivo = nota.Length <= 500 ? nota : nota[..500];
            }
            var c = await Crear(p, req, OrigenesCita.SinCuenta, soloPublicos: true);
            return new CitaSinCuentaRes { Fecha = c.Fecha, Hora = c.Hora, Medico = c.Medico, Lugar = c.Lugar };
        }

        private async Task<ClinicaPaciente> PacientePara(CitaPacienteReq req, DateOnly? nacimiento = null, string? correo = null)
        {
            var doc = Documento(req.Documento);
            var p = await Db.ClinicaPacientes.FirstOrDefaultAsync(x => x.Documento == doc);
            if (p == null)
            {
                p = new ClinicaPaciente
                {
                    Documento = doc,
                    Nombre = (Texto(req.Nombre, 200, "Nombre") ?? throw new BadRequestException("Escribe el nombre del paciente.")).ToUpperInvariant(),
                    Telefono = TelefonoOpcional(req.Telefono),
                    FechaNacimiento = nacimiento,
                    Correo = CorreoOpcional(correo),
                    FechaCreacion = Ahora(),
                };
                Db.ClinicaPacientes.Add(p); // se guarda junto con la cita
            }
            else p.Telefono ??= TelefonoOpcional(req.Telefono);
            return p;
        }

        // ===================== Agenda del consultorio =====================

        /// <param name="actual">El que ya tiene la cita: vale aunque el médico lo haya quitado de su lista.</param>
        private async Task<string?> Tipo(string cmp, string? valor, string? actual = null)
        {
            var t = AppMedicoReglas.Limpiar(valor);
            return t == null || t == actual || (await Tipos(cmp)).Any(x => x.Nombre == t) ? t : throw new BadRequestException("Elige un tipo de cita de la lista.");
        }

        private static decimal? Precio(decimal? valor) =>
            valor is < 0 or > 99999 ? throw new BadRequestException("Revisa el valor de la cita.") : valor is { } v ? Math.Round(v, 2) : null;

        /// <summary>
        /// El consultorio puede usar cualquier hora de hoy en adelante mientras no se cruce con otra cita suya ni del paciente.
        /// Fuera de su horario, o en un día bloqueado, solo si lo pide a propósito (<paramref name="especial"/>).
        /// </summary>
        private async Task ValidarHora(string cmp, int pacienteId, DateOnly fecha, TimeOnly hora, int duracion, int? sedeId, bool especial, int citaId = 0)
        {
            var hoy = Hoy();
            if (fecha < hoy || fecha > hoy.AddYears(1)) throw new BadRequestException("Elige una fecha de hoy en adelante, hasta un año.");
            if (!ClinicaReglas.DuracionCita(duracion)) throw new BadRequestException("Revisa la duración de la cita: de 5 minutos a 8 horas.");
            if (hora.Second != 0 || hora.Hour * 60 + hora.Minute + duracion > 24 * 60) throw new BadRequestException("Revisa la hora de la cita.");
            if (sedeId != null && !await Db.Sedes.AnyAsync(s => s.Id == sedeId)) throw new BadRequestException("Elige una sede válida.");
            if (!especial)
            {
                if (await Db.ClinicaBloqueos.AnyAsync(b => b.Cmp == cmp && b.Fecha == fecha)) throw new BadRequestException("Ese día está bloqueado. Desbloquéalo o registra la cita con hora especial.");
                var dia = (int)fecha.DayOfWeek;
                var atiende = await Db.ClinicaAgendas.AnyAsync(a => a.Cmp == cmp)
                    ? await Db.ClinicaHorarios.AnyAsync(h => h.Cmp == cmp && h.DiaSemana == dia && h.SedeId == sedeId && h.Desde <= hora && h.Hasta > hora)
                    : ClinicaReglas.HorarioInicial(cmp).Any(h => h.DiaSemana == dia && h.SedeId == sedeId && h.Desde <= hora && h.Hasta > hora);
                if (!atiende)
                    throw new BadRequestException("Esa hora está fuera del horario de atención. Usa una hora especial.");
            }
            var delDia = await Db.ClinicaCitas.AsNoTracking()
                .Where(c => c.Fecha == fecha && c.Id != citaId && c.Estado != EstadosCita.Cancelada && (c.Cmp == cmp || c.PacienteId == pacienteId)).ToListAsync();
            var cruzadas = delDia.Where(c => ClinicaReglas.SeCruzan(hora, duracion, c.Hora, c.DuracionMin)).ToList();
            if (cruzadas.Any(c => c.Cmp == cmp)) throw new BadRequestException("Se cruza con otra cita de la agenda. Elige otra hora o una duración menor.");
            if (cruzadas.Count > 0) throw new BadRequestException("El paciente ya tiene una cita a esa hora.");
        }

        private async Task GuardarCita()
        {
            try { await Db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505", ConstraintName: "ux_clinica_cita_hora" })
            {
                throw new BadRequestException(HoraOcupada); // otro la tomó en el mismo instante
            }
        }

        /// <summary>Registra una cita desde la agenda del médico; si el paciente no existe lo crea (sin cuenta web).</summary>
        public async Task<CitaRes> Registrar(string cmp, CitaAgendaReq req)
        {
            if (!await MedicoHabilitado(cmp)) throw new BadRequestException("El médico no tiene acceso activo al portal.");
            if (req.FechaNacimiento is { } f && (f > Hoy() || f.Year < 1900)) throw new BadRequestException("Revisa la fecha de nacimiento.");
            var (tipo, valor, motivo) = (await Tipo(cmp, req.Tipo), Precio(req.Valor), Texto(req.Motivo, 500, "Nota"));
            var duracion = req.DuracionMin ?? await Db.ClinicaAgendas.Where(a => a.Cmp == cmp).Select(a => (int?)a.DuracionMin).FirstOrDefaultAsync() ?? 30;
            if (req.PacienteSedeId is { } deSede) (req.Documento, req.Nombre, req.Telefono) = await PacienteDeSede(cmp, deSede);
            var p = await PacientePara(req, req.FechaNacimiento, req.Correo);
            await ValidarHora(cmp, p.Id, req.Fecha, req.Hora, duracion, req.SedeId, req.HoraEspecial);
            var ahora = Ahora();
            var cita = new ClinicaCita
            {
                Paciente = p, Cmp = cmp, SedeId = req.SedeId, Fecha = req.Fecha, Hora = req.Hora, DuracionMin = duracion,
                Estado = req.PorConfirmar ? EstadosCita.Reservada : EstadosCita.Confirmada, Origen = OrigenesCita.Medico,
                Motivo = motivo, Tipo = tipo, Valor = valor, FechaCreacion = ahora, FechaModificacion = ahora,
            };
            Db.ClinicaCitas.Add(cita);
            if (req.Ficha != null && !await Db.ClinicaFichas.AnyAsync(x => x.PacienteId == p.Id && x.Cmp == cmp))
            {
                var ficha = new ClinicaFicha { Paciente = p, Cmp = cmp };
                LlenarFicha(ficha, req.Ficha);
                Db.ClinicaFichas.Add(ficha);
            }
            await GuardarCita();
            return (await ACitas(Db.ClinicaCitas.Where(c => c.Id == cita.Id))).Single();
        }

        /// <summary>Corrige los datos de una cita o la mueve. Solo se mueve si sigue pendiente.</summary>
        public async Task<CitaRes> Editar(string cmp, int id, CitaEditarReq req)
        {
            var c = await Db.ClinicaCitas.FirstOrDefaultAsync(x => x.Id == id && x.Cmp == cmp) ?? throw new NotFoundException("No se encontró la cita.");
            if (c.Estado == EstadosCita.Cancelada) throw new BadRequestException("La cita está cancelada y no se puede cambiar.");
            var (tipo, valor, motivo) = (await Tipo(cmp, req.Tipo, c.Tipo), Precio(req.Valor), Texto(req.Motivo, 500, "Nota"));
            var mover = req.Fecha != null && req.Hora != null;
            var (fecha, hora, sede) = mover ? (req.Fecha!.Value, req.Hora!.Value, req.SedeId) : (c.Fecha, c.Hora, c.SedeId);
            var duracion = req.DuracionMin ?? c.DuracionMin;
            if (c.CobroQbd && valor != c.Valor) throw new BadRequestException("El valor de esta cita lo cobra QBD y no se puede cambiar aquí.");
            if (mover || duracion != c.DuracionMin)
            {
                if (!EstadosCita.Abierta(c.Estado)) throw new BadRequestException($"La cita ya está {c.Estado.ToLowerInvariant()} y no se puede mover.");
                await ValidarHora(cmp, c.PacienteId, fecha, hora, duracion, sede, req.HoraEspecial || !mover, c.Id);
            }
            (c.Fecha, c.Hora, c.SedeId, c.DuracionMin) = (fecha, hora, sede, duracion);
            (c.Tipo, c.Valor, c.Motivo) = (tipo, valor, motivo);
            c.FechaModificacion = Ahora();
            await GuardarCita();
            return (await ACitas(Db.ClinicaCitas.Where(x => x.Id == id))).Single();
        }

        private async Task<CitaRes> Crear(ClinicaPaciente p, CitaCrearReq req, string origen, bool soloPublicos)
        {
            var motivo = Texto(req.Motivo, 500, "Motivo");
            var hoy = Hoy();
            if (req.Fecha < hoy || req.Fecha > hoy.AddDays(ClinicaReglas.MaxDiasAdelante)) throw new BadRequestException("Elige una fecha dentro de los próximos 60 días.");
            var cmp = AppMedicoReglas.NormalizarCmp(req.Cmp);
            var general = cmp.Length == 0;

            // El paciente no puede estar en dos consultas a la vez
            var suyas = await Db.ClinicaCitas.AsNoTracking().Where(c => c.PacienteId == p.Id && c.Fecha == req.Fecha && c.Estado != EstadosCita.Cancelada).ToListAsync();

            var libres = await Libres(general ? null : cmp, req.Fecha, req.Fecha, soloPublicos || general);
            var candidatos = libres.Where(x => (x.Value.GetValueOrDefault(req.Fecha) ?? new()).Contains((req.Hora, req.SedeId))).Select(x => x.Key).ToList();
            if (candidatos.Count == 0) throw new BadRequestException(HoraOcupada);
            // Consulta general: al médico con menos citas ese día
            var carga = await Db.ClinicaCitas.Where(c => candidatos.Contains(c.Cmp) && c.Fecha == req.Fecha && c.Estado != EstadosCita.Cancelada)
                .GroupBy(c => c.Cmp).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            var elegido = candidatos.OrderBy(c => carga.GetValueOrDefault(c)).ThenBy(c => c, StringComparer.Ordinal).First();
            var duracion = await Db.ClinicaAgendas.Where(a => a.Cmp == elegido).Select(a => (int?)a.DuracionMin).FirstOrDefaultAsync() ?? 30;
            if (suyas.Any(c => ClinicaReglas.SeCruzan(req.Hora, duracion, c.Hora, c.DuracionMin)))
                throw new BadRequestException("El paciente ya tiene una cita a esa hora.");

            var ahora = Ahora();
            var cita = new ClinicaCita
            {
                Paciente = p, Cmp = elegido, SedeId = req.SedeId, Fecha = req.Fecha, Hora = req.Hora, DuracionMin = duracion,
                Estado = origen is OrigenesCita.Paciente or OrigenesCita.SinCuenta ? EstadosCita.Reservada : EstadosCita.Confirmada,
                EsGeneral = general, Origen = origen, Motivo = motivo, FechaCreacion = ahora, FechaModificacion = ahora,
            };
            Db.ClinicaCitas.Add(cita);
            await GuardarCita();
            return (await ACitas(Db.ClinicaCitas.Where(c => c.Id == cita.Id))).Single();
        }

        // ===================== Consultar y cambiar =====================

        public async Task<List<CitaRes>> Citas(string? cmp, DateOnly? desde, DateOnly? hasta, int? sedeId = null, string? estado = null)
        {
            var d = desde ?? Hoy();
            var h = hasta ?? d.AddDays(30);
            if (h.DayNumber - d.DayNumber > 366) throw new BadRequestException("Elige un rango de hasta un año.");
            var q = Db.ClinicaCitas.Where(c => c.Fecha >= d && c.Fecha <= h);
            if (cmp != null) q = q.Where(c => c.Cmp == cmp);
            if (sedeId != null) q = q.Where(c => c.SedeId == sedeId);
            if (!string.IsNullOrWhiteSpace(estado)) q = q.Where(c => c.Estado == estado);
            return await ACitas(q.OrderBy(c => c.Fecha).ThenBy(c => c.Hora).ThenBy(c => c.Id).Take(1000));
        }

        /// <summary>Sin documento verificado solo ve las citas que él mismo reservó.</summary>
        public Task<List<CitaRes>> CitasDe(ClinicaPaciente p) => ACitas(Db.ClinicaCitas
            .Where(c => c.PacienteId == p.Id && (p.Verificado || c.Origen == OrigenesCita.Paciente))
            .OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Hora).Take(200), paraPaciente: true);

        /// <summary>Cambia el estado. <paramref name="cmp"/> null = personal de QBD.</summary>
        public async Task<CitaRes> CambiarEstado(int id, string? cmp, CitaEstadoReq req)
        {
            var c = await Db.ClinicaCitas.FirstOrDefaultAsync(x => x.Id == id && (cmp == null || x.Cmp == cmp)) ?? throw new NotFoundException("No se encontró la cita.");
            var estado = (req.Estado ?? "").Trim().ToUpperInvariant();
            if (!EstadosCita.Todos.Contains(estado) || estado == EstadosCita.Reservada) throw new BadRequestException("Ese estado no es válido.");
            // El consultorio puede corregir una ausencia marcada por error
            var deshacer = cmp != null && c.Estado == EstadosCita.NoAsistio && estado == EstadosCita.Confirmada;
            if (!EstadosCita.Abierta(c.Estado) && !deshacer) throw new BadRequestException($"La cita ya está {c.Estado.ToLowerInvariant()} y no se puede cambiar.");
            if (estado is EstadosCita.Atendida or EstadosCita.NoAsistio && c.Fecha > Hoy()) throw new BadRequestException("La cita todavía no ha pasado.");
            if (cmp == null && estado == EstadosCita.Confirmada && c is not { Pagado: > 0 } and not { Valor: 0 })
                throw new BadRequestException("La cita se confirma al registrar el adelanto.");
            if (estado == EstadosCita.Atendida) ComprobarIngreso(c);
            if (estado == EstadosCita.NoAsistio && c.Ingreso != null) throw new BadRequestException("El paciente ya ingresó a la consulta.");
            var respuesta = Texto(req.Respuesta, 500, "Mensaje");
            if (estado == EstadosCita.Cancelada && respuesta == null) throw new BadRequestException("Escribe el motivo: el paciente lo verá.");
            c.Estado = estado;
            c.Respuesta = respuesta ?? c.Respuesta;
            c.FechaModificacion = Ahora();
            await Db.SaveChangesAsync();
            return (await ACitas(Db.ClinicaCitas.Where(x => x.Id == id))).Single();
        }

        public async Task<CitaRes> CancelarPropia(ClinicaPaciente p, int id)
        {
            var c = await Db.ClinicaCitas.FirstOrDefaultAsync(x => x.Id == id && x.PacienteId == p.Id && (p.Verificado || x.Origen == OrigenesCita.Paciente))
                ?? throw new NotFoundException("No se encontró la cita.");
            if (!EstadosCita.Abierta(c.Estado) || c.Fecha.ToDateTime(c.Hora) <= Ahora()) throw new BadRequestException("Esa cita ya no se puede cancelar.");
            c.Estado = EstadosCita.Cancelada;
            c.Respuesta = "Cancelada por el paciente.";
            c.FechaModificacion = Ahora();
            await Db.SaveChangesAsync();
            return (await ACitas(Db.ClinicaCitas.Where(x => x.Id == id), paraPaciente: true)).Single();
        }

        /// <summary>Nombre de un paciente ya registrado, para reservarle sin volver a escribirlo. null si no existe.</summary>
        public async Task<string?> NombrePorDocumento(string? documento)
        {
            var doc = Documento(documento);
            return await Db.ClinicaPacientes.Where(p => p.Documento == doc).Select(p => p.Nombre).FirstOrDefaultAsync();
        }
    }
}
