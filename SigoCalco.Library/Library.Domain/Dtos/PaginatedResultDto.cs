namespace Library.Domain.Dtos
{
    public class PaginatedResultDto<T>
    {
        public List<T> items { get; set; } = new();
        public int total { get; set; }
        public int page { get; set; }
        public int take { get; set; }
        public int pages { get; set; }
    }
}