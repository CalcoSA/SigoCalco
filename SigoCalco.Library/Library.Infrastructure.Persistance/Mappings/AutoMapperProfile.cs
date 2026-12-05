using Library.Domain.Models;
using Library.Domain.Dtos;
using AutoMapper;

namespace Library.Infrastructure.Persistance.Mappings
{
    public class AutoMapperProfile : Profile
    {
        public AutoMapperProfile()
        {
            CreateMap<Permission, PermissionDto>();
        }
    }
}