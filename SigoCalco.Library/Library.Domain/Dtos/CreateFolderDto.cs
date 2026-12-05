namespace Library.Domain.Dtos
{
    public class CreateFolderDto
    {
        public int parent_folder_id { get; set; }
        public string folder_name { get; set; } = null!;
        public List<CreateFolderPermissionDto> permissions { get; set; } = new();
    }
}