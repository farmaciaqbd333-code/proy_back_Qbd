using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Request;
using Proy_back_QBD.Dto.Response;
using Proy_back_QBD.Models;
using Proy_back_QBD.Request;

namespace Proy_back_QBD.Services
{
    public class MedicoService : IMedicoService
    {
        private readonly ApiContext _context;
        private readonly IMapper _mapper;
        public MedicoService(ApiContext context, IMapper mapper)
        {
            _context = context;
            _mapper = mapper;
        }

        public async Task<MedicoCreateResponse?> Crear(MedicoCreateReq request)
        {
            MedicoCreateResponse response = new MedicoCreateResponse();
            Persona persona = _mapper.Map<Persona>(request.PersonaCReq);
            persona.ModificadorId = persona.CreadorId;
            var tipo = TiposMedico.Normalizar(request.Tipo);
            request.Cmp = string.IsNullOrWhiteSpace(request.Cmp) ? null : request.Cmp.Trim().ToUpperInvariant();
            if (tipo == TiposMedico.Clinica)
            {
                if (request.Cmp == null)
                    request.Cmp = await SiguienteCodigoClinica();
                else if (!TiposMedico.EsCodigoClinica(request.Cmp))
                {
                    response.Msg = $"El código de una clínica empieza con {TiposMedico.PrefijoCodigo} (por ejemplo {TiposMedico.PrefijoCodigo}0001). Déjalo vacío y se genera solo.";
                    return response;
                }
                // El código entra a la app: no puede ser de otra clínica (una misma clínica sí puede estar en varias sedes)
                var otroNombre = await _context.Medicos.Where(m => m.Cmp == request.Cmp)
                    .Select(m => m.Persona!.NombreCompleto).FirstOrDefaultAsync();
                if (otroNombre != null && !MismoNombre(otroNombre, request.PersonaCReq?.NombreCompleto))
                {
                    response.Msg = $"El código {request.Cmp} ya es de {otroNombre.Trim()}.";
                    return response;
                }
            }
            else if (TiposMedico.EsCodigoClinica(request.Cmp))
            {
                response.Msg = $"Un CMP no puede empezar con {TiposMedico.PrefijoCodigo}: esos códigos son de clínicas.";
                return response;
            }
            bool existe = await _context.Medicos
                .AnyAsync(p => p.Cmp == request.Cmp && p.SedeId == request.SedeId);
            if (existe)
            {
                response.Msg = tipo == TiposMedico.Clinica ? "Ya existe este código en la sede" : "Ya existe este CMP";
                return response;
            }
            await _context.Personas.AddAsync(persona);
            await _context.SaveChangesAsync();
            Medico medico = _mapper.Map<Medico>(request);

            medico.PersonaId = persona.Id;
            medico.ModificadorId = medico.CreadorId;
            medico.Tipo = tipo;
            await _context.Medicos.AddAsync(medico);
            await _context.SaveChangesAsync();
            response.Msg = "Creado Exitosamente";
            response.MedicoRes = medico;
            return response;
        }

        public async Task<MedicoUpdateResponse?> Actualizar(int id, MedicoUpdateReq request)
        {
            MedicoUpdateResponse response = new MedicoUpdateResponse();
            Medico? medico = await _context.Medicos
                                            .Include(i => i.Persona)
                                            .FirstOrDefaultAsync(fod => fod.Id == id);
            if (medico == null)
            {
                response.Msg = "no se encontró";
                return response;
            }
            var tipo = request.Tipo == null ? medico.Tipo : TiposMedico.Normalizar(request.Tipo);
            var cmp = string.IsNullOrWhiteSpace(request.Cmp) ? null : request.Cmp.Trim().ToUpperInvariant();
            if (tipo == TiposMedico.Clinica && !TiposMedico.EsCodigoClinica(cmp))
            {
                response.Msg = $"El código de una clínica empieza con {TiposMedico.PrefijoCodigo} (por ejemplo {TiposMedico.PrefijoCodigo}0001).";
                return response;
            }
            if (tipo == TiposMedico.Medico && TiposMedico.EsCodigoClinica(cmp))
            {
                response.Msg = $"Un CMP no puede empezar con {TiposMedico.PrefijoCodigo}: esos códigos son de clínicas.";
                return response;
            }
            _mapper.Map(request, medico);
            _mapper.Map(request.PersonaCReq, medico.Persona);
            medico.Tipo = tipo;
            response.Msg = "Medico Actualizado";
            response.MedicoRes = medico;
            await _context.SaveChangesAsync();
            return response;
        }
        public async Task<Medico?> Eliminar(int id)
        {
            Medico? medico = await _context.Medicos
            .Include(a => a.Persona)
            .FirstOrDefaultAsync(a => a.Id == id);
            _context.Remove(medico);
            await _context.SaveChangesAsync();
            return medico;
        }

        public async Task<List<MedicoFindAllResponse?>> Obtener(int sedeId)
        {
            List<MedicoFindAllResponse>? response = await _context.Medicos
            .Include(a => a.Especialidad)
            .Include(a => a.Persona)
            .Where(w => w.SedeId == sedeId)
            .Select(a => new MedicoFindAllResponse
            {
                Id = a.Id,
                DesEspecialidad = a.Especialidad.Nombre,
                EspecialidadId = a.Especialidad.Id,
                NumeroEspecialidad = a.NumeroEspecialidad,
                Persona = _mapper.Map<PersMedRes2>(a.Persona),
                NombreCompleto = $"{a.Persona.NombreCompleto} ",
                Cmp = a.Cmp,
                Tipo = a.Tipo
            })
            .ToListAsync();

            if (response == null)
            {
                return null;
            }
            return response;
        }

        /// <summary>Siguiente código libre: CL0001, CL0002... (mira todas las sedes).</summary>
        private async Task<string> SiguienteCodigoClinica()
        {
            var codigos = await _context.Medicos
                .Where(m => m.Cmp != null && m.Cmp.StartsWith(TiposMedico.PrefijoCodigo))
                .Select(m => m.Cmp!).ToListAsync();
            var mayor = codigos.Select(c => int.TryParse(c[TiposMedico.PrefijoCodigo.Length..], out var n) ? n : 0)
                .DefaultIfEmpty(0).Max();
            return $"{TiposMedico.PrefijoCodigo}{mayor + 1:D4}";
        }

        private static bool MismoNombre(string a, string? b) =>
            string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

        public async Task<MedicoFindIdResponse?> ObtenerById(int id)
        {
            MedicoFindIdResponse? response = await _context.Medicos
            .Include(a => a.Especialidad)
            .Include(a => a.Persona)
            .Where(a => a.Id == id)
            .Select(a => new MedicoFindIdResponse
            {
                Id = a.Id,
                EspecialidadId = a.EspecialidadId,
                NumeroEspecialidad = a.NumeroEspecialidad,
                PersonaFk = _mapper.Map<PersMedRes>(a.Persona),
                Cmp = a.Cmp,
                Tipo = a.Tipo,
            })
            .FirstAsync();

            if (response == null)
            {
                return null;
            }
            return response;
        }
    }
}