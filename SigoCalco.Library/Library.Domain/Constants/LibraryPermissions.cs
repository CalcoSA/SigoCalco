namespace Library.Domain.Constants
{
    public static class LibraryPermissions
    {
        public const string ManageFolder = "GESTIONAR_CARPETA";
        public const string ManageDocument = "GESTIONAR_DOCUMENTO";
        public const string ViewFolder = "VER_CARPETA";
        public const string ViewDocument = "VER_DOCUMENTO";
        public const string ManageFolderPermissions = "GESTIONAR_PERMISOS_DE_CARPETA";

        public static readonly IReadOnlyCollection<string> All =
            Array.AsReadOnly(new[]
            {
                ManageFolder,
                ManageDocument,
                ViewFolder,
                ViewDocument,
                ManageFolderPermissions
            });
    }
}