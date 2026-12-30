using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Dto.AppMedico;
using Proy_back_QBD.Dto.Clinica;
using Proy_back_QBD.Models.Clinica;
using Proy_back_QBD.Services.AppMedico;

namespace Proy_back_QBD.Services.Clinica
{
    // Lo que el consultorio (médico o asistente) hace sobre su agenda: ficha del paciente, repetir, notas y cancelar el día.
    public partial class ClinicaCitas
    {
        public const int MaxRepeticiones = 60;
        private const int MaxFoto = 300_000; // caracteres
        private const string InicioFoto = "data:image/jpeg;base64,";
        private static readonly string[] Sexos = { "Masculino", "Femenino" };
        private static readonly string[] EstadosCiviles = { "Soltero(a)", "Casado(a)", "Conviviente", "Divorciado(a)", "Viudo(a)" };
        private static readonly string[] Zonas = { "Urbana", "Rural" };

        // ===================== Ficha del paciente =====================

        private static string? Opcion(string? valor, string[] opciones, string campo)
        {
            var t = AppMedicoReglas.Limpiar(valor);
            return t == null || opciones.Contains(t) ? t : throw new BadRequestException($"{campo}: elige una opción de la lista.");
        }

        private static string? FotoValida(string? foto)
        {
            if (string.IsNullOrWhiteSpace(foto)) return null;
            if (foto.Length > MaxFoto) throw new BadRequestException("La foto es muy pesada.");
            var datos = new byte[foto.Length];
            if (!foto.StartsWith(InicioFoto, StringComparison.Ordinal) || !Convert.TryFromBase64String(foto[InicioFoto.Length..], datos, out var n)
                || n < 4 || datos[0] != 0xFF || datos[1] != 0xD8 || datos[2] != 0xFF)
                throw new BadRequestException("La foto no es válida.");
            return foto;
        }

        private static void LlenarFicha(ClinicaFicha f, FichaDatos d)
        {
            if (d.Peso is <= 0 or > 500) throw new BadRequestException("Revisa el peso (en kilos).");
            if (d.Altura is < 20 or > 260) throw new BadRequestException("Revisa la altura (en centímetros).");
            f.Telefono2 = TelefonoOpcional(d.Telefono2);
            f.Sexo = Opcion(d.Sexo, Sexos, "Sexo");
            f.EstadoCivil = Opcion(d.EstadoCivil, EstadosCiviles, "Estado civil");
            f.Profesion = Texto(d.Profesion, 120, "Profesión");
            f.Seguro = Texto(d.Seguro, 120, "Seguro de salud");
            f.Credencial = Texto(d.Credencial, 60, "N.º de seguro");
            f.Responsable = Texto(d.Responsable, 200, "Responsable");
            f.ResponsableDocumento = AppMedicoReglas.Limpiar(d.ResponsableDocumento) is { } doc ? Documento(doc) : null;
            f.Procedencia = Texto(d.Procedencia, 120, "Procedencia");
            f.Peso = d.Peso is { } p ? Math.Round(p, 1) : null;
            f.Altura = d.Altura;
            f.Direccion = Texto(d.Direccion, 200, "Dirección");
            f.Referencia = Texto(d.Referencia, 200, "Referencia");
            f.Distrito = Texto(d.Distrito, 100, "Distrito");
            f.Ciudad = Texto(d.Ciudad, 100, "Ciudad");
            f.Zona = Opcion(d.Zona, Zonas, "Zona");
            f.Aviso = Texto(d.Aviso, 200, "Aviso importante");
            f.Info = Texto(d.Info, 2000, "Información adicional");
            f.Foto = FotoValida(d.Foto);
            f.FechaModificacion = Ahora();
        }

        /// <summary>El consultorio corrige nombre y contacto solo de un paciente que es únicamente suyo y no tiene cuenta web.</summary>
        private async Task<bool> DatosEditables(ClinicaPaciente p, string cmp) =>
            p.ContrasenaHash == null
            && !await Db.ClinicaCitas.AnyAsync(c => c.PacienteId == p.Id && c.Cmp != cmp)
            && !await Db.ClinicaAtenciones.AnyAsync(a => a.PacienteId == p.Id && a.Cmp != cmp)
            && !await Db.ClinicaRecetas.AnyAsync(r => r.PacienteId == p.Id && r.Cmp != cmp);

        public async Task<FichaRes> Ficha(string cmp, int pacienteId)
        {
            var p = await PacienteDe(cmp, pacienteId);
            var f = await Db.ClinicaFichas.AsNoTracking().FirstOrDefaultAsync(x => x.PacienteId == pacienteId && x.Cmp == cmp) ?? new ClinicaFicha();
            return new FichaRes
            {
                Paciente = APaciente(p), DatosEditables = await DatosEditables(p, cmp),
                Ficha = new FichaDatos
                {
                    Telefono2 = f.Telefono2, Sexo = f.Sexo, EstadoCivil = f.EstadoCivil, Profesion = f.Profesion, Seguro = f.Seguro, Credencial = f.Credencial,
                    Responsable = f.Responsable, ResponsableDocumento = f.ResponsableDocumento, Procedencia = f.Procedencia, Peso = f.Peso, Altura = f.Altura,
                    Direccion = f.Direccion, Referencia = f.Referencia, Distrito = f.Distrito, Ciudad = f.Ciudad, Zona = f.Zona, Aviso = f.Aviso, Info = f.Info, Foto = f.Foto,
                },
            };
        }

        public async Task<FichaRes> GuardarFicha(string cmp, int pacienteId, FichaReq req)
        {
            var p = await PacienteDe(cmp, pacienteId);
            if (await DatosEditables(p, cmp))
            {
                if (req.FechaNacimiento is { } n && (n > Hoy() || n.Year < 1900)) throw new BadRequestException("Revisa la fecha de nacimiento.");
                p.Nombre = (Texto(req.Nombre, 200, "Nombre") ?? throw new BadRequestException("Escribe el nombre del paciente.")).ToUpperInvariant();
                p.Telefono = TelefonoOpcional(req.Telefono);
                p.Correo = CorreoOpcional(req.Correo);
                p.FechaNacimiento = req.FechaNacimiento;
            }
            var f = await Db.ClinicaFichas.FirstOrDefaultAsync(x => x.PacienteId == pacienteId && x.Cmp == cmp);
            if (f == null) Db.ClinicaFichas.Add(f = new ClinicaFicha { PacienteId = pacienteId, Cmp = cmp });
            LlenarFicha(f, req.Ficha);
            await Db.SaveChangesAsync();
            return await Ficha(cmp, pacienteId);
        }

        // ===================== Pacientes de la sede =====================

        /// <summary>Sedes donde el médico figura en el directorio.</summary>
        private async Task<List<int>> SedesDe(string cmp) =>
            (await AppMedicoConsultas.FilasDelCmp(Db, cmp).ToListAsync())
                .Where(f => f.SedeId > 0 && AppMedicoReglas.NormalizarCmp(f.Cmp) == cmp).Select(f => f.SedeId).Distinct().ToList();

        /// <summary>
        /// Pacientes de las sedes del médico, por nombre o documento completo, que aún no están en su lista.
        /// Pocos por búsqueda y con el documento oculto: alcanza para elegirlos, no para descargar el padrón de la sede.
        /// </summary>
        public async Task<List<PacienteBusquedaRes>> PacientesDeSede(string cmp, string? texto)
        {
            var t = AppMedicoReglas.Limpiar(texto) ?? "";
            string? documento = null;
            var palabras = Array.Empty<string>();
            if (t.Any(char.IsAsciiDigit))
            {
                documento = t.Replace(" ", "").ToUpperInvariant();
                if (!AppMedicoReglas.DocumentoValido(documento)) return new();
            }
            else
            {
                palabras = AppMedicoReglas.SinTildes(t).Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(6).ToArray();
                if (palabras.Sum(p => p.Length) < AppMedicoReglas.MinBusquedaPaciente) return new();
            }
            var filas = new List<FilaPaciente>();
            foreach (var sede in await SedesDe(cmp))
                filas.AddRange(await AppMedicoConsultas.Pacientes(Db, sede, documento, palabras).Take(AppMedicoReglas.MaxPacientes).ToListAsync());

            var documentos = filas.Select(f => f.Dni).ToList();
            var propios = await PacientesDe(cmp).Where(p => documentos.Contains(p.Documento)).Select(p => p.Documento).ToListAsync();
            return filas.Where(f => f.Dni == null || !propios.Contains(f.Dni))
                .DistinctBy(f => (f.Dni, AppMedicoReglas.SinTildes(f.Nombre.Trim())))
                .OrderBy(f => f.Nombre.Trim()).Take(AppMedicoReglas.MaxPacientes)
                .Select(f => new PacienteBusquedaRes { Id = f.Id, Nombre = f.Nombre.Trim(), Documento = AppMedicoReglas.OcultarDocumento(f.Dni) }).ToList();
        }

        /// <summary>Datos de un paciente de la sede para su cita, si su documento sirve.</summary>
        /// <param name="cmp">Solo de las sedes de ese médico; null = de cualquiera (personal de QBD).</param>
        public async Task<PacienteElegidoRes> PacienteDeSede(string? cmp, int pacienteId)
        {
            var sedes = cmp == null ? new List<int>() : await SedesDe(cmp);
            var p = await Db.Pacientes.AsNoTracking().Where(x => x.Id == pacienteId && (cmp == null || sedes.Contains(x.SedeId)) && x.Persona != null)
                .Select(x => new { x.Persona!.Dni, x.Persona.NombreCompleto, x.Persona.Telefono }).FirstOrDefaultAsync()
                ?? throw new BadRequestException("Ese paciente no está registrado en tu sede. Búscalo de nuevo.");
            var doc = (p.Dni ?? "").Replace(" ", "").ToUpperInvariant();
            if (!AppMedicoReglas.DocumentoValido(doc))
                throw new BadRequestException("Este paciente no tiene un documento válido en QBD. Regístralo con «+ Nuevo».");
            // En el directorio hay documentos de relleno (11111111): la cita no debe caer en otra persona
            var registrado = await Db.ClinicaPacientes.Where(x => x.Documento == doc).Select(x => x.Nombre).FirstOrDefaultAsync();
            if (registrado != null && !MismaPersona(registrado, p.NombreCompleto))
                throw new BadRequestException("El documento de este paciente ya está a nombre de otra persona. Pide a QBD que lo corrija o regístralo con «+ Nuevo».");
            var telefono = AppMedicoReglas.Limpiar(p.Telefono);
            return new PacienteElegidoRes(doc, (p.NombreCompleto ?? "").Trim(), AppMedicoReglas.TelefonoValido(telefono) ? telefono : null);
        }

        /// <summary>Mismo nombre aunque cambien el orden, las tildes o falte alguno: comparten dos palabras (o la única que hay).</summary>
        private static bool MismaPersona(string? a, string? b)
        {
            static HashSet<string> Palabras(string? n) => AppMedicoReglas.SinTildes(n ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            var (x, y) = (Palabras(a), Palabras(b));
            var minimo = Math.Min(2, Math.Min(x.Count, y.Count));
            return minimo > 0 && x.Intersect(y).Count() >= minimo;
        }

        // ===================== Tipos de cita =====================

        private async Task<List<TipoCitaDto>> Tipos(string cmp)
        {
            var propios = await Db.ClinicaTiposCita.AsNoTracking().Where(t => t.Cmp == cmp).OrderBy(t => t.Orden)
                .Select(t => new TipoCitaDto { Nombre = t.Nombre, Valor = t.Valor, Periodos = t.Periodos, Color = t.Color }).ToListAsync();
            return propios.Count > 0 ? propios : TiposCita.Iniciales.Select(t => new TipoCitaDto { Nombre = t.Nombre, Color = t.Color }).ToList();
        }

        /// <summary>Reemplaza los tipos del médico. Las citas ya registradas conservan el suyo.</summary>
        public async Task<List<TipoCitaDto>> GuardarTipos(string cmp, List<TipoCitaDto> req)
        {
            if (req.Count is 0 or > 20) throw new BadRequestException("Deja entre 1 y 20 tipos de cita.");
            var nuevos = req.Select((t, i) => new ClinicaTipoCita
            {
                Cmp = cmp, Orden = i, Valor = Precio(t.Valor),
                Nombre = Texto(t.Nombre, 30, "Tipo de cita") ?? throw new BadRequestException("Escribe el nombre de cada tipo de cita."),
                Periodos = t.Periodos is >= 1 and <= 8 ? t.Periodos : throw new BadRequestException("Los períodos van de 1 a 8."),
                Color = System.Text.RegularExpressions.Regex.IsMatch(t.Color ?? "", "^#[0-9a-fA-F]{6}\\z") ? t.Color!.ToLowerInvariant() : throw new BadRequestException("Elige un color válido."),
            }).ToList();
            if (nuevos.Select(t => t.Nombre.ToUpperInvariant()).Distinct().Count() != nuevos.Count) throw new BadRequestException("Hay dos tipos de cita con el mismo nombre.");
            Db.ClinicaTiposCita.RemoveRange(await Db.ClinicaTiposCita.Where(t => t.Cmp == cmp).ToListAsync());
            Db.ClinicaTiposCita.AddRange(nuevos);
            await Db.SaveChangesAsync();
            return await Tipos(cmp);
        }

        // ===================== Repetir y cancelar varias =====================

        /// <summary>Copia la cita a otras fechas. Las que no se pueden registrar se devuelven con el motivo; las demás se guardan.</summary>
        public async Task<RepetirRes> Repetir(string cmp, int id, RepetirReq req)
        {
            var c = await Db.ClinicaCitas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Cmp == cmp) ?? throw new NotFoundException("No se encontró la cita.");
            if (c.Estado == EstadosCita.Cancelada) throw new BadRequestException("La cita está cancelada y no se puede repetir.");
            if (!await MedicoHabilitado(cmp)) throw new BadRequestException("El médico no tiene acceso activo al portal.");
            var fechas = (req.Fechas ?? new()).OrderBy(f => f.Fecha).ThenBy(f => f.Hora).ToList();
            if (fechas.Count == 0) throw new BadRequestException("Elige al menos una fecha.");
            if (fechas.Count > MaxRepeticiones) throw new BadRequestException($"Puedes repetir la cita hasta {MaxRepeticiones} veces.");
            var ids = new List<int>();
            var res = new RepetirRes();
            foreach (var f in fechas)
            {
                var ahora = Ahora();
                var nueva = new ClinicaCita
                {
                    PacienteId = c.PacienteId, Cmp = cmp, SedeId = c.SedeId, Fecha = f.Fecha, Hora = f.Hora, DuracionMin = c.DuracionMin,
                    Estado = EstadosCita.Reservada, Origen = OrigenesCita.Medico, Motivo = c.Motivo, Tipo = c.Tipo, Valor = c.Valor,
                    FechaCreacion = ahora, FechaModificacion = ahora,
                };
                try
                {
                    await ValidarHora(cmp, c.PacienteId, f.Fecha, f.Hora, c.DuracionMin, c.SedeId, req.HoraEspecial);
                    Db.ClinicaCitas.Add(nueva);
                    await GuardarCita(); // una por una: la siguiente ya ve a esta al comprobar cruces
                    ids.Add(nueva.Id);
                }
                catch (BadRequestException ex)
                {
                    Db.Entry(nueva).State = EntityState.Detached;
                    res.Omitidas.Add(new OmitidaRes { Fecha = f.Fecha, Hora = f.Hora, Motivo = ex.Message });
                }
            }
            res.Creadas = await ACitas(Db.ClinicaCitas.Where(x => ids.Contains(x.Id)).OrderBy(x => x.Fecha).ThenBy(x => x.Hora));
            return res;
        }

        private async Task<List<CitaRes>> CancelarVarias(IQueryable<ClinicaCita> query, string? motivo)
        {
            var respuesta = Texto(motivo, 500, "Motivo") ?? throw new BadRequestException("Escribe el motivo: el paciente lo verá.");
            var citas = await query.Where(c => c.Estado == EstadosCita.Reservada || c.Estado == EstadosCita.Confirmada).ToListAsync();
            foreach (var c in citas) (c.Estado, c.Respuesta, c.FechaModificacion) = (EstadosCita.Cancelada, respuesta, Ahora());
            await Db.SaveChangesAsync();
            var ids = citas.Select(c => c.Id).ToList();
            return await ACitas(Db.ClinicaCitas.Where(c => ids.Contains(c.Id)).OrderBy(c => c.Fecha).ThenBy(c => c.Hora));
        }

        /// <summary>Cancela las citas pendientes del mismo paciente posteriores a esta. Esta no se toca.</summary>
        public async Task<List<CitaRes>> CancelarFuturas(string cmp, int id, MotivoReq req)
        {
            var c = await Db.ClinicaCitas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Cmp == cmp) ?? throw new NotFoundException("No se encontró la cita.");
            var hoy = Hoy();
            return await CancelarVarias(Db.ClinicaCitas.Where(x => x.Cmp == cmp && x.PacienteId == c.PacienteId && x.Fecha >= hoy
                && (x.Fecha > c.Fecha || (x.Fecha == c.Fecha && x.Hora > c.Hora))), req.Motivo);
        }

        /// <summary>Cancela todas las citas pendientes de un día y, si lo piden, lo bloquea.</summary>
        public async Task<List<CitaRes>> CancelarDia(string cmp, CancelarDiaReq req)
        {
            if (req.Fecha < Hoy()) throw new BadRequestException("Ese día ya pasó.");
            if (req.Bloquear && !await Db.ClinicaBloqueos.AnyAsync(b => b.Cmp == cmp && b.Fecha == req.Fecha))
                Db.ClinicaBloqueos.Add(new ClinicaBloqueo { Cmp = cmp, Fecha = req.Fecha }); // se guarda junto con las citas
            return await CancelarVarias(Db.ClinicaCitas.Where(c => c.Cmp == cmp && c.Fecha == req.Fecha), req.Motivo);
        }

        // ===================== Anotación del día =====================

        public async Task<List<NotaDiaDto>> Notas(string cmp, DateOnly desde, DateOnly hasta) =>
            await Db.ClinicaNotasDia.AsNoTracking().Where(n => n.Cmp == cmp && n.Fecha >= desde && n.Fecha <= hasta).OrderBy(n => n.Fecha)
                .Take(400).Select(n => new NotaDiaDto { Fecha = n.Fecha, Texto = n.Texto }).ToListAsync();

        /// <summary>Texto vacío = borrarla.</summary>
        public async Task<NotaDiaDto> GuardarNota(string cmp, NotaDiaDto req)
        {
            if (Math.Abs(req.Fecha.DayNumber - Hoy().DayNumber) > 730) throw new BadRequestException("Elige una fecha más cercana.");
            var texto = Texto(req.Texto, 2000, "Anotación");
            var n = await Db.ClinicaNotasDia.FirstOrDefaultAsync(x => x.Cmp == cmp && x.Fecha == req.Fecha);
            if (texto == null) { if (n != null) Db.ClinicaNotasDia.Remove(n); }
            else if (n != null) n.Texto = texto;
            else Db.ClinicaNotasDia.Add(new ClinicaNotaDia { Cmp = cmp, Fecha = req.Fecha, Texto = texto });
            await Db.SaveChangesAsync();
            return new NotaDiaDto { Fecha = req.Fecha, Texto = texto };
        }
    }
}
