using Microsoft.AspNetCore.Mvc;
using Proy_back_QBD.Dto.Response;
using Proy_back_QBD.Data;
using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Dto.Request;
using Proy_back_QBD.Models;
using AutoMapper;
using Proy_back_QBD.Request;
using System.Diagnostics;
using System.Globalization;

namespace Proy_back_QBD.Services
{
    public class AsistenciaService : IAsistenciaService
    {
        private readonly ApiContext _context;
        private readonly IMapper _mapper;
        public AsistenciaService(ApiContext context, IMapper mapper)
        {
            _context = context;
            _mapper = mapper;

        }

        public async Task<AsistenciaByIdRes?> ObtenerPorId(int id, int año, int mes, int sedeId)
        {
            if (id == null || año <= 0 || mes <= 0 || mes > 12)
            {
                return null;
            }
            DateTime fechaFiltro = new DateTime(año, mes, 1, 0, 0, 0);

            var lista = await _context.Asistencias
                .Where(a => a.CreadorId == id && a.FechaCreacion.AddHours(-5).Year == año && a.FechaCreacion.AddHours(-5).Month == mes && a.SedeId == sedeId)
                .GroupBy(a => a.FechaCreacion.AddHours(-5).Date)
                .Select(g => new FechaConHoras
                {
                    Dia = g.Key.ToString("dddd", new CultureInfo("es-ES")) + "-" + g.Key.Day,

                    HoraEntrada = g.Where(x => x.Tipo.Equals("entrada"))
                       .OrderBy(x => x.HoraMarcada)
                       .Select(x => x.HoraMarcada.ToString())
                       .FirstOrDefault(),

                    HoraSalida = g.Where(x => x.Tipo.Equals("salida"))
                      .OrderByDescending(x => x.HoraMarcada)
                      .Select(x => x.HoraMarcada.ToString())
                      .FirstOrDefault(),
                    HoraAlmuerzo = g.Where(x => x.Tipo.Equals("almuerzo"))
                      .OrderBy(x => x.HoraMarcada)
                      .Select(x => x.HoraMarcada.ToString())
                      .FirstOrDefault(),
                    HoraRegreso = g.Where(x => x.Tipo.Equals("regreso"))
                      .OrderByDescending(x => x.HoraMarcada)
                      .Select(x => x.HoraMarcada.ToString())
                      .FirstOrDefault(),
                })
                .ToListAsync();

            if (lista == null || lista.Count == 0)
            {
                return null;
            }

            AsistenciaByIdRes? response = await _context.Usuarios
                .Include(a => a.Persona)
                .Where(w => w.Id == id && w.SedeId == sedeId)
                .Select(a => new AsistenciaByIdRes
                {
                    NombreCompleto = $"{a.Persona.NombreCompleto}",
                    Entrada = a.HorarioEntrada,
                    Salida = a.HorarioSalida,
                    Almuerzo = a.HorarioAlmuerzo,
                    Regreso = a.HorarioRegreso,
                    HorariosDia = a.HorariosDia.OrderBy(h => h.DiaSemana).Select(h => new HorarioDiaDto
                    {
                        DiaSemana = h.DiaSemana,
                        Libre = h.Libre,
                        HorarioEntrada = h.HorarioEntrada,
                        HorarioSalida = h.HorarioSalida,
                        HorarioAlmuerzo = h.HorarioAlmuerzo,
                        HorarioRegreso = h.HorarioRegreso,
                    }).ToList(),
                    Asistencias = lista
                }).FirstOrDefaultAsync();

            if (response == null)
            {
                return null;
            }
            response.Asistencias = lista;
            return response;
        }


        public async Task<CalculoPagoRes?> ObtenerCalculoPago(int usuarioId, int anio, int mes)
        {
            CalculoPago? calculo = await _context.CalculosPago
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UsuarioId == usuarioId && c.Anio == anio && c.Mes == mes);

            return calculo == null ? null : await ArmarCalculoPagoRes(calculo);
        }

        /// <summary>Crea o reemplaza el cálculo del mes. Devuelve null si el colaborador no existe.</summary>
        public async Task<CalculoPagoRes?> GuardarCalculoPago(int usuarioId, int anio, int mes, CalculoPagoReq request, int modificadorId)
        {
            if (!await _context.Usuarios.AnyAsync(u => u.Id == usuarioId))
            {
                return null;
            }

            CalculoPago? calculo = await _context.CalculosPago
                .FirstOrDefaultAsync(c => c.UsuarioId == usuarioId && c.Anio == anio && c.Mes == mes);

            if (calculo == null)
            {
                calculo = new CalculoPago { UsuarioId = usuarioId, Anio = anio, Mes = mes };
                _context.CalculosPago.Add(calculo);
            }

            calculo.Datos = request.Datos;
            calculo.PagoFinal = request.PagoFinal;
            calculo.ModificadorId = modificadorId;
            calculo.FechaModificacion = DateTime.Now;
            await _context.SaveChangesAsync();

            return await ArmarCalculoPagoRes(calculo);
        }

        private async Task<CalculoPagoRes> ArmarCalculoPagoRes(CalculoPago calculo)
        {
            string? modificadoPor = await _context.Usuarios
                .Where(u => u.Id == calculo.ModificadorId)
                .Select(u => u.Persona!.NombreCompleto)
                .FirstOrDefaultAsync();

            return new CalculoPagoRes
            {
                Datos = calculo.Datos,
                PagoFinal = calculo.PagoFinal,
                ModificadoPor = modificadoPor,
                FechaModificacion = calculo.FechaModificacion,
            };
        }

        public async Task<int?> ObtenerSedeParaMarcar(int? usuarioId)
        {
            return await _context.Usuarios
                .Where(u => u.Id == usuarioId && u.Estado)
                .Select(u => u.SedeId)
                .FirstOrDefaultAsync();
        }

        public async Task<Asistencia?> Crear(AsistenciaCreateReq request)
        {
            string? tipoAsistencia = request.Tipo;
            if (tipoAsistencia == null)
            {
                return null;
            }
            tipoAsistencia = tipoAsistencia.ToLower();
            DateTime horaMarcada = DateTime.Now;
            Usuario? usuario = await _context.Usuarios
                .AsNoTracking()
                .Include(a => a.HorariosDia)
                .FirstOrDefaultAsync(a => a.Id == request.CreadorId);
            HorarioSemanal horario = usuario == null
                ? HorarioSemanal.DeFijo(null, null)
                : HorarioSemanal.Crear(usuario.HorarioEntrada, usuario.HorarioSalida, usuario.HorarioAlmuerzo, usuario.HorarioRegreso, usuario.HorariosDia);

            // Con horario rotativo cuenta el horario del día en que empezó el turno: la entrada usa el de hoy;
            // almuerzo, regreso y salida, el del día de la última entrada en curso (turno que cruza la medianoche).
            DateOnly diaTurno = DateOnly.FromDateTime(horaMarcada);
            if (tipoAsistencia != "entrada")
            {
                DateOnly? diaEntrada = await DiaDeEntradaEnCurso(request.CreadorId);
                if (diaEntrada != null)
                {
                    diaTurno = diaEntrada.Value;
                }
            }
            HorarioDia horarioDia = horario.DelDia(diaTurno);
            TimeOnly? horaAsignada = horarioDia.Libre ? null : tipoAsistencia switch
            {
                "entrada" => horarioDia.Entrada,
                "salida" => horarioDia.Salida,
                "almuerzo" => horarioDia.Almuerzo,
                "regreso" => horarioDia.Regreso,
                _ => null
            };
            // Sin horario cargado para ese tipo (o día libre), la marca igual se guarda (sin calcular atraso ni extra)
            bool tieneHorario = horaAsignada != null;
            TimeSpan diferencia;
            DateTime horaAsignada2 = diaTurno.ToDateTime(horaAsignada.GetValueOrDefault());
            // Turno que cruza la medianoche: lo que va antes de la entrada es del día siguiente
            if (tieneHorario && tipoAsistencia != "entrada" && horarioDia.Entrada != null && horaAsignada < horarioDia.Entrada)
            {
                horaAsignada2 = horaAsignada2.AddDays(1);
            }
            Asistencia asistencia = _mapper.Map<Asistencia>(request);
            diferencia = (horaAsignada2 - horaMarcada).Duration();
            Debug.WriteLine(diferencia);
            if (tieneHorario && tipoAsistencia.Trim().ToUpper().Equals("ENTRADA") && horaMarcada > horaAsignada2)
            {
                asistencia.TiempoAtraso = diferencia;
            }
            else
            {
                asistencia.TiempoAtraso = null;
            }

            if (tieneHorario && tipoAsistencia.Trim().ToUpper().Equals("SALIDA") && horaMarcada > horaAsignada2)
            {
                asistencia.TiempoExtra = diferencia;
            }
            else
            {
                asistencia.TiempoExtra = null;
            }
            asistencia.HoraMarcada = TimeOnly.FromDateTime(horaMarcada);
            asistencia.HoraAsignada = horaAsignada;
            // creador_id es quien recibe la marca; modificador_id, quien la hizo
            asistencia.ModificadorId = request.RegistradoPorId ?? asistencia.CreadorId;
            _context.Asistencias.Add(asistencia);
            await _context.SaveChangesAsync();
            return asistencia;
        }

        /// <summary>Día (de Lima) de la última entrada del usuario que sigue vigente (últimas 20 h), o null.</summary>
        private async Task<DateOnly?> DiaDeEntradaEnCurso(int? usuarioId)
        {
            DateTime ahoraLima = EstadoTurno.AhoraLima();
            DateTime desdeUtc = EstadoTurno.DesdeParaConsulta(ahoraLima);
            var entradas = (await _context.Asistencias
                    .Where(a => a.CreadorId == usuarioId && a.Tipo != null && a.Tipo.ToLower() == "entrada" && a.FechaCreacion >= desdeUtc)
                    .Select(a => a.FechaCreacion)
                    .ToListAsync())
                .Select(EstadoTurno.ALima)
                .Where(e => e <= ahoraLima && ahoraLima - e <= EstadoTurno.VigenciaEntrada)
                .ToList();
            return entradas.Count == 0 ? null : DateOnly.FromDateTime(entradas.Max());
        }

    }
}