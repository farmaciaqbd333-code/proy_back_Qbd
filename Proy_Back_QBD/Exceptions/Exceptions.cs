using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace proy_back_Qbd.Exceptions
{
    public class BadRequestException : Exception
    {
        public BadRequestException(string message) : base(message) { }
    }
    public class ServerException : Exception
    {
        // Conserva la excepción original: el manejador de errores la recorre para explicar fallas de la base
        public ServerException(string message,Exception e) : base(message, e) { }
    }

    public class NotFoundException : Exception
    {
        public NotFoundException(string message) : base(message) { }
    }
}