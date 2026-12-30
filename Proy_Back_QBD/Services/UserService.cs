using proy_back_Qbd.Exceptions;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Request;
using Proy_back_QBD.Dto.Response;
using Proy_back_QBD.Models;
using Proy_back_QBD.Request;
using Proy_back_QBD.Security;

namespace Proy_back_QBD.Services
{
    public class UserService : IUserService
    {
        private readonly ApiContext _context;
        private readonly IMapper _mapper;
        public UserService(ApiContext context, IMapper mapper)
        {
            _context = context;
            _mapper = mapper;
        }
        public async Task<UsuarioLoginDataRes?> ValidarLogin(string codigo, string contrasena)
        {
            var codigoLimpio = (codigo ?? string.Empty).Trim();
            if (codigoLimpio.Length == 0 || string.IsNullOrEmpty(contrasena))
            {
                return null;
            }

            Usuario? usuario = await _context.Usuarios
                .Include(a => a.Persona)
                .Include(a => a.Sede)
                .Include(a => a.Tipo)
                .Include(a => a.HorariosDia)
                .FirstOrDefaultAsync(a => a.Codigo != null && a.Codigo.Trim() == codigoLimpio && a.Estado == true);

            if (usuario == null || !Contrasenas.Verificar(contrasena, usuario.Contrasena))
            {
                return null;
            }

            // Contraseñas sin cifrar (decisión del negocio): si alguna quedó cifrada,
            // se vuelve a guardar en texto para que el administrador pueda verla.
            if (Contrasenas.EsHash(usuario.Contrasena))
            {
                usuario.Contrasena = contrasena.Trim();
                await _context.SaveChangesAsync();
            }

            return new UsuarioLoginDataRes
            {
                NombreCompleto = usuario.Persona?.NombreCompleto,
                TipoUsuario = usuario.Tipo?.Nombre,
                TipoId = usuario.Tipo?.Id ?? usuario.TipoId,
                Sede = usuario.Sede?.Nombre,
                Dni = usuario.Persona?.Dni,
                SedeId = usuario.Sede?.Id ?? usuario.SedeId,
                Id = usuario.Id,
                IdGeneral = usuario.IdGeneral,
                AccesoClinica = usuario.AccesoClinica,
                Estado = usuario.Estado,
                // Con horario rotativo, la salida de hoy
                HorarioSalida = HorarioDe(usuario).DelDia(DateOnly.FromDateTime(EstadoTurno.AhoraLima())).Salida ?? usuario.HorarioSalida,
            };
        }

        private static HorarioSemanal HorarioDe(Usuario u) =>
            HorarioSemanal.Crear(u.HorarioEntrada, u.HorarioSalida, u.HorarioAlmuerzo, u.HorarioRegreso, u.HorariosDia);

        private static readonly string[] NombresDia = { "domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado" };

        /// <summary>
        /// Valida el horario rotativo que llega del front y lo convierte en filas.
        /// Cada día debe tener entrada y salida o estar marcado como libre; al menos un día debe tener turno.
        /// </summary>
        public static List<UsuarioHorarioDia> HorariosDiaDesde(IEnumerable<HorarioDiaDto> dias)
        {
            var lista = dias.ToList();
            if (lista.Count == 0)
            {
                return new();
            }
            if (lista.Any(d => d.DiaSemana < 0 || d.DiaSemana > 6))
            {
                throw new BadRequestException("Día de la semana inválido en el horario (0 = domingo … 6 = sábado).");
            }
            if (lista.GroupBy(d => d.DiaSemana).Any(g => g.Count() > 1))
            {
                throw new BadRequestException("El horario tiene un día de la semana repetido.");
            }
            var incompleto = lista.FirstOrDefault(d => !d.Libre && (d.HorarioEntrada == null || d.HorarioSalida == null));
            if (incompleto != null)
            {
                throw new BadRequestException($"El {NombresDia[incompleto.DiaSemana]} necesita hora de entrada y de salida, o márcalo como día libre.");
            }
            if (lista.All(d => d.Libre))
            {
                throw new BadRequestException("El horario rotativo necesita al menos un día de trabajo.");
            }
            return lista
                .OrderBy(d => d.DiaSemana)
                .Select(d => new UsuarioHorarioDia
                {
                    DiaSemana = d.DiaSemana,
                    Libre = d.Libre,
                    // Un día libre no guarda horas
                    HorarioEntrada = d.Libre ? null : d.HorarioEntrada,
                    HorarioSalida = d.Libre ? null : d.HorarioSalida,
                    HorarioAlmuerzo = d.Libre ? null : d.HorarioAlmuerzo,
                    HorarioRegreso = d.Libre ? null : d.HorarioRegreso,
                })
                .ToList();
        }
        public async Task<Usuario?> Crear(UsuarioCreateReq request)
        {
            Persona persona = _mapper.Map<Persona>(request.Persona);
            persona.ModificadorId = persona.CreadorId;
            await _context.Personas.AddAsync(persona);
            await _context.SaveChangesAsync();
            Usuario usuario = _mapper.Map<Usuario>(request);
            if (string.IsNullOrWhiteSpace(usuario.Contrasena))
            {
                throw new BadRequestException("La contraseña es obligatoria.");
            }
            usuario.Contrasena = usuario.Contrasena.Trim();
            usuario.PersonaId = persona.Id;
            usuario.Modificador = persona.Creador;
            usuario.Codigo = $"{ObtenerIniciales(persona.NombreCompleto)}{persona.FechaNacimiento:ddMM}";
            usuario.HorariosDia = HorariosDiaDesde(request.HorariosDia ?? new());
            await _context.Usuarios.AddAsync(usuario);
            await _context.SaveChangesAsync();
            return usuario;
        }
        public async Task<Usuario?> Eliminar(int id)
        {
            Usuario? usuario = await _context.Usuarios.FirstOrDefaultAsync(a => a.Id == id);
            if (usuario == null)
            {
                return null;
            }
            _context.Usuarios.Remove(usuario);
            await _context.SaveChangesAsync();
            return usuario;
        }

        public async Task<Usuario?> Actualizar(int id, UsuarioUpdateReq request)
        {
            Usuario? usuario = await _context.Usuarios
            .Include(a => a.Persona)
            .Include(a => a.HorariosDia)
            .FirstOrDefaultAsync(a => a.Id == id);
            if (usuario == null)
            {
                return null;
            }
            // null = el cliente no envió el horario por día: se deja como está
            if (request.HorariosDia != null)
            {
                var nuevos = HorariosDiaDesde(request.HorariosDia);
                _context.UsuarioHorariosDia.RemoveRange(usuario.HorariosDia);
                usuario.HorariosDia = nuevos;
            }
            var contrasenaAnterior = usuario.Contrasena;
            var accesoClinica = request.AccesoClinica ?? usuario.AccesoClinica; // null = el cliente no lo envió
            _mapper.Map(request, usuario);
            usuario.AccesoClinica = accesoClinica;
            // Contraseña vacía = no se cambia; una nueva se guarda tal cual
            usuario.Contrasena = string.IsNullOrWhiteSpace(request.Contrasena)
                ? contrasenaAnterior
                : request.Contrasena.Trim();
            usuario.Codigo = $"{ObtenerIniciales(usuario.Persona.NombreCompleto)}{usuario.Persona.FechaNacimiento:ddMM}";
            _mapper.Map(request.Persona, usuario.Persona);
            await _context.SaveChangesAsync();
            return usuario;
        }

        public async Task<List<UsuarioParaMarcarRes>> ListarParaMarcar(int sedeId)
        {
            return await _context.Usuarios
                .Where(a => a.TipoId != Roles.Admin && a.Estado && a.SedeId == sedeId)
                .OrderBy(a => a.Persona!.NombreCompleto)
                .Select(a => new UsuarioParaMarcarRes
                {
                    Id = a.Id,
                    Codigo = a.Codigo,
                    NombreCompleto = a.Persona!.NombreCompleto,
                })
                .ToListAsync();
        }

        public async Task<List<TipoUsuarioRes>> ListarTipos()
        {
            return await _context.TiposUsuario
                .Where(t => t.Id != null && t.Id != Roles.Admin)
                .OrderBy(t => t.Id)
                .Select(t => new TipoUsuarioRes { Id = t.Id!.Value, Nombre = t.Nombre ?? "" })
                .ToListAsync();
        }

        public async Task<string?> BloqueoDeIngreso(int usuarioId, DateTime ahoraLima)
        {
            var u = await _context.Usuarios
                .AsNoTracking()
                .Include(a => a.HorariosDia)
                .FirstOrDefaultAsync(a => a.Id == usuarioId);
            return u == null ? null : EstadoTurno.MotivoSinIngreso(u.TipoId, HorarioDe(u), ahoraLima);
        }

        public Task<List<UsuarioListaRes>?> Listar() => Listar(EstadoTurno.AhoraLima());

        /// <param name="ahoraLima">Hora de Lima con la que se calcula el estado de turno (se pasa en los tests).</param>
        public async Task<List<UsuarioListaRes>?> Listar(DateTime ahoraLima)
        {
            List<UsuarioListaRes>? response = await _context.Usuarios
            .Where(a => a.TipoId != 1)
            .Include(a => a.Tipo)
            .Include(a => a.Sede)
            .Select(a => new UsuarioListaRes
            {
                Id = a.Id,
                IdGeneral = a.IdGeneral,
                AccesoClinica = a.AccesoClinica,
                Contrasena = a.Contrasena, // visible para quien gestiona usuarios (el controlador la oculta a los demás)
                HorarioEntrada = a.HorarioEntrada,
                HorarioAlmuerzo = a.HorarioAlmuerzo,
                HorarioRegreso = a.HorarioRegreso,
                HorarioSalida = a.HorarioSalida,
                HorariosDia = a.HorariosDia.OrderBy(h => h.DiaSemana).Select(h => new HorarioDiaDto
                {
                    DiaSemana = h.DiaSemana,
                    Libre = h.Libre,
                    HorarioEntrada = h.HorarioEntrada,
                    HorarioSalida = h.HorarioSalida,
                    HorarioAlmuerzo = h.HorarioAlmuerzo,
                    HorarioRegreso = h.HorarioRegreso,
                }).ToList(),
                CQFP = a.CQFP,
                TipoUsuario = a.Tipo.Nombre,
                TipoUsuarioId = a.TipoId,
                Codigo = a.Codigo,
                Estado = a.Estado,
                PersonaRes = new PersonaRes
                {
                    Id = a.Persona.Id,
                    NombreCompleto = a.Persona.NombreCompleto,
                    FechaNacimiento = a.Persona.FechaNacimiento,
                    Dni = a.Persona.Dni,
                    Sede = a.Sede.Nombre,
                    SedeId = a.SedeId,
                    Telefono = a.Persona.Telefono,
                }
            })
            .ToListAsync();

            await CompletarEstadoTurno(response, ahoraLima);
            return response;
        }

        /// <summary>Calcula ACTIVO / INACTIVO / BAJA con el horario y las entradas marcadas hoy y ayer.</summary>
        private async Task CompletarEstadoTurno(List<UsuarioListaRes> usuarios, DateTime ahoraLima)
        {
            // fecha_creacion está en UTC: desde el inicio de ayer en Lima
            DateTime desdeUtc = EstadoTurno.DesdeParaConsulta(ahoraLima);
            var marcas = await _context.Asistencias
                .Where(a => a.Tipo != null && (a.Tipo.ToLower() == "entrada" || a.Tipo.ToLower() == "salida") && a.FechaCreacion >= desdeUtc)
                .Select(a => new { a.CreadorId, a.FechaCreacion, EsEntrada = a.Tipo!.ToLower() == "entrada" })
                .ToListAsync();
            var entradas = marcas.Where(m => m.EsEntrada).ToList();
            var marcasPorUsuario = marcas
                .GroupBy(m => m.CreadorId)
                .ToDictionary(g => g.Key, g => g.Select(m => (Lima: EstadoTurno.ALima(m.FechaCreacion), m.EsEntrada)).ToList());
            var diasPorUsuario = entradas
                .GroupBy(a => a.CreadorId)
                .ToDictionary(g => g.Key, g => (IReadOnlyCollection<DateOnly>)g.Select(a => EstadoTurno.DiaLima(a.FechaCreacion)).ToHashSet());

            foreach (UsuarioListaRes u in usuarios)
            {
                IReadOnlyCollection<DateOnly> dias = u.Id != null && diasPorUsuario.TryGetValue(u.Id.Value, out var d) ? d : Array.Empty<DateOnly>();
                HorarioSemanal horario = HorarioSemanal.Crear(u.HorarioEntrada, u.HorarioSalida, u.HorarioAlmuerzo, u.HorarioRegreso,
                    u.HorariosDia.Select(h => new UsuarioHorarioDia
                    {
                        DiaSemana = h.DiaSemana,
                        Libre = h.Libre,
                        HorarioEntrada = h.HorarioEntrada,
                        HorarioSalida = h.HorarioSalida,
                    }));
                u.EstadoTurno = EstadoTurno.Calcular(u.Estado ?? true, u.TipoUsuarioId, horario, dias, ahoraLima);
                u.MotivoTurno = EstadoTurno.Motivo(u.Estado ?? true, u.TipoUsuarioId, horario, dias, ahoraLima);

                var propias = u.Id != null && marcasPorUsuario.TryGetValue(u.Id.Value, out var m) ? m : new();
                var hoy = EstadoTurno.AsistenciaHoy(
                    propias.Where(x => x.EsEntrada).Select(x => x.Lima),
                    propias.Where(x => !x.EsEntrada).Select(x => x.Lima),
                    ahoraLima);
                u.AsistenciaHoy = hoy.Estado;
                u.HoraEntradaHoy = hoy.Entrada?.ToString("HH:mm");
                u.HoraSalidaHoy = hoy.Salida?.ToString("HH:mm");
            }
        }
        public async Task<UsuarioByIdRes?> ObtenerById(int id)
        {
            UsuarioByIdRes? response = await _context.Usuarios
            .Where(a => a.Id == id)
            .Include(a => a.Tipo)
            .Include(a => a.Sede)
            .Select(a => new UsuarioByIdRes
            {
                Id = a.Id,
                IdGeneral = a.IdGeneral,
                AccesoClinica = a.AccesoClinica,
                Contrasena = a.Contrasena, // visible para quien gestiona usuarios (el controlador la oculta a los demás)
                HorarioEntrada = a.HorarioEntrada,
                HorarioAlmuerzo = a.HorarioAlmuerzo,
                HorarioRegreso = a.HorarioRegreso,
                HorarioSalida = a.HorarioSalida,
                HorariosDia = a.HorariosDia.OrderBy(h => h.DiaSemana).Select(h => new HorarioDiaDto
                {
                    DiaSemana = h.DiaSemana,
                    Libre = h.Libre,
                    HorarioEntrada = h.HorarioEntrada,
                    HorarioSalida = h.HorarioSalida,
                    HorarioAlmuerzo = h.HorarioAlmuerzo,
                    HorarioRegreso = h.HorarioRegreso,
                }).ToList(),
                CQFP = a.CQFP,
                TipoUsuario = a.Tipo.Nombre,
                Codigo = a.Codigo,
                Estado = a.Estado,
                PersonaRes = new PersonaRes
                {
                    Id = a.Persona.Id,
                    NombreCompleto = a.Persona.NombreCompleto,
                    FechaNacimiento = a.Persona.FechaNacimiento,
                    Dni = a.Persona.Dni,
                    Sede = a.Sede.Nombre,
                    Telefono = a.Persona.Telefono,
                }
            })
            .FirstOrDefaultAsync();
            return response;
        }
        private string ObtenerIniciales(string nombreCompleto)
        {
            if (string.IsNullOrWhiteSpace(nombreCompleto))
                return string.Empty;

            var palabras = nombreCompleto
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);

            return string.Concat(palabras.Select(p => char.ToUpper(p[0])));
        }

        public async Task<List<AutorizadoEla>?> Lista2(int sedeId)
        {
            var sede = await _context.Sedes.FirstOrDefaultAsync(s => s.Id == sedeId);
            bool esCentral = sedeId == 15 || (sede != null && sede.Nombre != null && sede.Nombre.ToUpper().Contains("CENTRAL"));

            var query = _context.Usuarios
                .Include(i => i.Persona)
                .AsQueryable();

            if (esCentral)
            {
                // Incluir usuarios que:
                // 1. Pertenezcan a la sede Central directamente (SedeId == sedeId)
                // 2. O que les hayan dado acceso a Central (IdGeneral == 1 => tiene acceso a módulo central)
                // 3. O que sean administradores (TipoId == 1)
                query = query.Where(w => w.SedeId == sedeId || w.IdGeneral == 1 || w.TipoId == 1);
            }
            else
            {
                query = query.Where(w => w.SedeId == sedeId);
            }

            List<AutorizadoEla>? lista = await query
                .Where(w => w.Estado == true && w.Persona != null)
                .Select(s => new AutorizadoEla
                {
                    Id = s.Id,
                    Rol = s.TipoId,
                    NombreCompleto = s.Persona.NombreCompleto,
                })
                .ToListAsync();

            if (lista == null)
            {
                return null;
            }
            return lista;
        }

        public async Task<Usuario?> CambiarEstado(int id, bool estado)
        {
            var usuario = await _context.Usuarios.FindAsync(id);
            if (usuario == null)
            {
                return null;
            }

            usuario.Estado = estado;
            _context.Usuarios.Update(usuario);
            await _context.SaveChangesAsync();
            return usuario;
        }
    }
}