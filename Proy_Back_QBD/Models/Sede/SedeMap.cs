// ApoderadoMappingProfile.cs
using AutoMapper;
using Proy_back_QBD.Dto.Request;
using Proy_back_QBD.Models;
using Proy_back_QBD.Request; // Asegúrate de incluir el espacio de nombres correcto

namespace Proy_back_QBD.Profiles
{
    public class SedeMappingProfile : Profile
    {
        public SedeMappingProfile()
        {
            // Mapeo entre ApoderadoCreate y Apoderado
            // El horario lo pone el controlador (valida y responde 400 si está mal)
            CreateMap<SedeCreateReq, Sede>()
            .ForMember(a => a.HorarioJson, options => options.Ignore());
            CreateMap<SedeUpdateReq, Sede>()
            .ForMember(a => a.Id, options => options.Ignore())
            .ForMember(a => a.FechaCreacion, options => options.Ignore())
            .ForMember(a => a.CreadorId, options => options.Ignore())
            // El horario se guarda aparte, en SedeService
            .ForMember(a => a.HorarioJson, options => options.Ignore())
            // Lo que no viene en la petición (null) se conserva: antes, al editar una sede
            // se borraban sus mensajes de WhatsApp y la meta, que ese formulario no envía.
            .ForAllMembers(options => options.Condition((origen, destino, valor) => valor != null))
            ;
            // Otros mapeos si es necesario
        }
    }

}