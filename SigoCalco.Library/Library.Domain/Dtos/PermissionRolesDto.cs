namespace Library.Domain.Dtos
{
    public class PermissionRolesDto
    {
        public int permission_id { get; set; }
        public string permission_name { get; set; } = null!;
        public List<int> role_ids { get; set; } = new();
    }
}