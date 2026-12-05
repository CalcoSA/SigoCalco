using Library.Application.Interfaces;
using Library.Domain.Interfaces;
using Library.Domain.Dtos;
using AutoMapper;

namespace Library.Application.Services
{
    public class PermissionApplication : IPermissionApplication
    {
        private readonly IPermissionRepository _permissionRepository;
        private readonly IMapper _mapper;

        public PermissionApplication(IPermissionRepository permissionRepository,
            IMapper mapper)
        {
            _permissionRepository = permissionRepository;
            _mapper = mapper;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para obtener todos los Permisos.
        /// </summary>
        /// <returns>Type: IEnumerable<PermissionDto> - Lista con la información solicitada</returns>
        public async Task<IEnumerable<PermissionDto>> GetAll()
        {
            var permissions = await _permissionRepository.GetAll();
            var responsePermission = _mapper.Map<IEnumerable<PermissionDto>>(permissions.OrderBy(x => x.permission_id));

            return responsePermission;
        }
    }
}