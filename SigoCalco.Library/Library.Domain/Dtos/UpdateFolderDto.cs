namespace Library.Domain.Dtos
{
    public class UpdateFolderDto
    {
        public string folder_name { get; set; } = null!;
        public List<CreateFolderPermissionDto> permissions { get; set; } = new();
    }
}