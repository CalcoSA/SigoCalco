namespace Library.Domain.Models
{
    public partial class RolePermission
    {
        public int role_permission_id { get; set; }
        public int role_id { get; set; }
        public int permission_id { get; set; }
        public int? created_by { get; set; }
        public DateTime created_at { get; set; }
        public virtual Permission permission { get; set; } = null!;
    }
}