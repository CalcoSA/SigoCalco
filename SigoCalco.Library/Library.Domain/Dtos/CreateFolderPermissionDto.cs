namespace Library.Domain.Dtos
{
    public class CreateFolderPermissionDto
    {
        public int permission_id { get; set; }
        public string access_mode { get; set; } = "INHERIT";
        public List<int> role_ids { get; set; } = new();
    }
}