namespace Library.Domain.Dtos
{
    public class TrashPurgeResultDto
    {
        public int trash_id { get; set; }
        public int? document_version_id { get; set; }
        public int deleted_folders { get; set; }
        public int deleted_documents { get; set; }
        public int deleted_versions { get; set; }
        public int deleted_files { get; set; }
        public int deleted_trash_records { get; set; }
    }
}