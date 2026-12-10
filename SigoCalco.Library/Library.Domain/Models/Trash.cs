namespace Library.Domain.Models
{
    public partial class Trash
    {
        public int trash_id { get; set; }
        public int? root_trash_id { get; set; }
        public int? folder_id { get; set; }
        public int? document_id { get; set; }
        public int? document_version_id { get; set; }
        public DateTime expires_at { get; set; }
        public string status { get; set; } = null!;
        public int? purge_started_by { get; set; }
        public DateTime? purge_started_at { get; set; }
        public string? last_error { get; set; }
        public virtual Trash? root_trash { get; set; }
        public virtual Folder? folder { get; set; }
        public virtual Document? document { get; set; }
        public virtual DocumentVersion? documentVersion { get; set; }
        public virtual ICollection<Trash> Inverseroot_trash { get; set; } = new List<Trash>();
    }
}