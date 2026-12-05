using Library.Infrastructure.Persistance.Data;
using Library.Domain.Interfaces;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Repositories
{
    public class PermissionRepository : Repository<Permission>, IPermissionRepository
    {
        public PermissionRepository(SigoCalcoContext context) : base(context)
        {

        }
    }
}