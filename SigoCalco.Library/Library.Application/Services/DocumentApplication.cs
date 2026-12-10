using Library.Application.Interfaces;
using Library.Domain.Interfaces;
using Library.Domain.Constants;
using Library.Domain.Models;
using Library.Domain.Dtos;
using System.Data;
using AutoMapper;

namespace Library.Application.Services
{
    public class DocumentApplication : IDocumentApplication
    {        
        private readonly IRolePermissionRepository _rolePermissionRepository;
        private readonly IPermissionApplication _permissionApplication;
        private readonly IDocumentRepository _documentRepository;
        private readonly IFolderRepository _folderRepository;
        private readonly ITrashRepository _trashRepository;
        private readonly IStorageService _storageService;
        private readonly IMapper _mapper;

        public DocumentApplication(IRolePermissionRepository rolePermissionRepository,
            IPermissionApplication permissionApplication,
            IDocumentRepository documentRepository,
            IFolderRepository folderRepository,
            ITrashRepository trashRepository,
            IStorageService storageService,
            IMapper mapper)
        {
            _rolePermissionRepository = rolePermissionRepository;
            _permissionApplication = permissionApplication;
            _documentRepository = documentRepository;
            _folderRepository = folderRepository;
            _trashRepository = trashRepository;
            _storageService = storageService;
            _mapper = mapper;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para consultar la última versión de todos los documentos pertenecientes a una carpeta.
        /// </summary>
        /// <param name="folderId">Type: int - Identificador de la carpeta</param>
        /// <param name="roleId">Type: int - Identificador del rol autenticado</param>
        /// <returns>Type: IEnumerable DocumentDto - Lista con la información solicitada</returns>
        public async Task<IEnumerable<DocumentDto>> GetByFolderId(int folderId, int roleId)
        {
            var folderPath = await _folderRepository.GetFolderPath(folderId);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta no existe o no está disponible.");

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

            if (!effectivePermissions.Contains(LibraryPermissions.ManageDocument) && !effectivePermissions.Contains(LibraryPermissions.ViewDocument))
            {
                throw new UnauthorizedAccessException("No tiene permisos para consultar los documentos de esta carpeta.");
            }

            var documents = await _documentRepository.GetByFolderId(folderId);

            var responseDocuments = _mapper.Map<IEnumerable<DocumentDto>>(documents);

            return responseDocuments;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para recuperar el archivo físico de una versión de documento.
        /// </summary>
        /// <param name="documentVersionId">Type: int - Identificador de la versión</param>
        /// <param name="roleId">Type: int - Identificador del rol autenticado</param>
        /// <param name="preview">Type: bool - Indica si se solicita una vista previa</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token de cancelación</param>
        /// <returns>Type: DocumentFileDto - Archivo solicitado</returns>
        public async Task<DocumentFileDto> GetFile(int documentVersionId, int roleId, bool preview, CancellationToken cancellationToken = default)
        {
            var documentVersion = await _documentRepository.GetVersionById(documentVersionId);

            if (documentVersion is null)
                throw new KeyNotFoundException("El documento o la versión solicitada no existe.");

            var folderPath = await _folderRepository.GetFolderPath(documentVersion.document.folder_id);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta no existe o no está disponible.");

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

            if (!effectivePermissions.Contains(LibraryPermissions.ManageDocument) && !effectivePermissions.Contains(LibraryPermissions.ViewDocument))
            {
                throw new UnauthorizedAccessException("No tiene permisos para acceder a este documento.");
            }

            var contentType = documentVersion.content_type.Split(';')[0].Trim().ToLowerInvariant();

            if (preview && contentType is not ("application/pdf" or "image/jpeg" or "image/png" or "image/gif" or "image/webp" or "text/plain"))
            {
                throw new NotSupportedException("El formato del documento no permite generar una vista previa.");
            }

            var content = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);

            try
            {
                await _storageService.Download(documentVersion.object_key, content, cancellationToken);

                content.Position = 0;

                if (preview)
                {
                    await ValidatePreviewContent(content, contentType, cancellationToken);

                    content.Position = 0;
                }

                return new DocumentFileDto
                {
                    document_name = documentVersion.document_name,
                    content_type = contentType == "text/plain" ? "text/plain; charset=utf-8" : contentType,
                    content = content
                };
            }
            catch
            {
                await content.DisposeAsync();
                throw;
            }
        }

        /// <summary>
        /// Método que valida la firma binaria de los formatos permitidos para vista previa.
        /// </summary>
        /// <param name="content">Type: Stream - Contenido del archivo</param>
        /// <param name="contentType">Type: string - Tipo de contenido del archivo</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token de cancelación</param>
        private static async Task ValidatePreviewContent(Stream content, string contentType, CancellationToken cancellationToken)
        {
            var signatureLength = contentType switch
            {
                "application/pdf" => 5,
                "image/jpeg" => 3,
                "image/png" => 8,
                "image/gif" => 6,
                "image/webp" => 12,
                "text/plain" => 0,
                _ => throw new NotSupportedException(
                    "El formato del documento no permite generar una vista previa.")
            };

            if (signatureLength == 0)
                return;

            if (content.Length < signatureLength)
                throw new NotSupportedException("El contenido del documento no corresponde al formato indicado.");

            var signature = new byte[signatureLength];

            await content.ReadExactlyAsync(signature.AsMemory(), cancellationToken);

            var isValid = contentType switch
            {
                "application/pdf" =>
                    signature.AsSpan().SequenceEqual("%PDF-"u8),

                "image/jpeg" =>
                    signature[0] == 0xFF &&
                    signature[1] == 0xD8 &&
                    signature[2] == 0xFF,

                "image/png" =>
                    signature.AsSpan().SequenceEqual(
                        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),

                "image/gif" =>
                    signature.AsSpan().SequenceEqual("GIF87a"u8) ||
                    signature.AsSpan().SequenceEqual("GIF89a"u8),

                "image/webp" =>
                    signature.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                    signature.AsSpan(8, 4).SequenceEqual("WEBP"u8),

                _ => false
            };

            if (!isValid)
                throw new NotSupportedException("El contenido del documento no corresponde al formato indicado.");
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para consultar la información detallada de un documento, su ubicación actual y todas sus versiones activas.
        /// </summary>
        /// <param name="documentId">Type: int - Identificador del documento</param>
        /// <param name="roleId">Type: int - Identificador del rol autenticado</param>
        /// <returns>Type: DocumentDetailDto - Información detallada del documento</returns>
        public async Task<DocumentDetailDto> GetById(int documentId, int roleId)
        {
            var document = await _documentRepository.GetDetailById(documentId);

            if (document is null)
                throw new KeyNotFoundException("El documento no existe o no está disponible.");

            var folderPath = await _folderRepository.GetFolderPath(document.folder_id);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta no existe o no está disponible.");

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

            if (!effectivePermissions.Contains(LibraryPermissions.ManageDocument) && !effectivePermissions.Contains(LibraryPermissions.ViewDocument))
            {
                throw new UnauthorizedAccessException("No tiene permisos para consultar la información detallada de este documento.");
            }

            var currentFolder = folderPath.Last();

            var responseDocument = _mapper.Map<DocumentDetailDto>(document);

            responseDocument.folder_name = currentFolder.folder_name;
            responseDocument.folder_path = string.Join(" / ", folderPath.Select(x => x.folder_name));
            responseDocument.total_versions = responseDocument.versions.Count;
            responseDocument.current_version_number = responseDocument.versions.FirstOrDefault()?.version_number;

            var trashedVersions = await _trashRepository.GetTrashedVersions(documentId);

            foreach (var trash in trashedVersions)
            {
                var version = _mapper.Map<TrashedDocumentVersionDto>(trash.documentVersion!);

                version.trash_id = trash.trash_id;
                version.expires_at = trash.expires_at;
                version.status = trash.status;

                responseDocument.trashed_versions.Add(version);
            }

            return responseDocument;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para crear un documento dentro de una carpeta.
        /// </summary>
        /// <param name="entity">Type: CreateDocumentDto - Información del documento</param>
        /// <param name="userId">Type: int - Identificador del usuario creador</param>
        /// <param name="roleId">Type: int - Identificador del rol autenticado</param>
        /// <param name="userLogin">Type: string - Usuario que realiza la creación</param>
        /// <param name="userName">Type: string? - Nombre completo del usuario creador</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token de cancelación</param>
        /// <returns>Type: int - Identificador del documento creado</returns>
        public async Task<int> Create(CreateDocumentDto entity, int userId, int roleId, string userLogin, string? userName, CancellationToken cancellationToken = default)
        {
            var folderPath = await _folderRepository.GetFolderPath(entity.folder_id);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta no existe o no está disponible.");

            var folder = folderPath.Last();

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

            if (!effectivePermissions.Contains(LibraryPermissions.ManageDocument))
                throw new UnauthorizedAccessException("No tiene permisos para cargar documentos en esta carpeta.");

            var documentName = entity.document_name.Trim();

            if (await _documentRepository.ExistsByName(folder.folder_id, documentName))
            {
                throw new DuplicateNameException("Ya existe un documento con el mismo nombre en esta carpeta.");
            }

            var fileSize = checked((uint)entity.content.Length);

            var documentUuid = Guid.NewGuid();
            var versionUuid = Guid.NewGuid();

            var objectKey = await _storageService.Upload(versionUuid, entity.content, entity.content_type, cancellationToken);

            var now = DateTime.UtcNow;

            try
            {
                var document = _mapper.Map<Document>(entity);

                document.document_uuid = documentUuid;
                document.document_name = documentName;
                document.created_by = userId;
                document.created_by_name = userName;
                document.created_at = now;

                var documentVersion = new DocumentVersion
                {
                    document_version_uuid = versionUuid,
                    version_number = 1,
                    document_name = documentName,
                    object_key = objectKey,
                    content_type = entity.content_type,
                    file_size = fileSize,
                    created_by = userId,
                    created_by_name = userName,
                    created_at = now
                };

                document.documentVersions.Add(documentVersion);

                var log = new Log
                {
                    action = "Crear",
                    module = "Biblioteca",
                    description = $"Se cargó el documento '{documentName}' " +
                                  $"en la carpeta '{folder.folder_name}' " +
                                  $"con la versión 1.",
                    user_name = userLogin,
                    created_at = now
                };

                await _documentRepository.CreateDocument(document, log);

                return document.document_id;
            }
            catch (DuplicateNameException)
            {
                try
                {
                    await _storageService.Delete(objectKey, CancellationToken.None);
                }
                catch
                {
                    
                }

                throw;
            }
            catch
            {
                throw;
            }
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para cargar una nueva versión de un documento existente.
        /// </summary>
        /// <param name="documentId">Type: int - Identificador del documento</param>
        /// <param name="entity">Type: CreateDocumentDto - Información del archivo</param>
        /// <param name="userId">Type: int - Identificador del usuario</param>
        /// <param name="roleId">Type: int - Identificador del rol autenticado</param>
        /// <param name="userLogin">Type: string - Usuario que realiza la creación</param>
        /// <param name="userName">Type: string? - Nombre completo del usuario</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token de cancelación</param>
        /// <returns>Type: DocumentVersionDetailDto - Información de la versión creada</returns>
        public async Task<DocumentVersionDetailDto> CreateVersion(int documentId, CreateDocumentDto entity, int userId, int roleId, string userLogin, string? userName, CancellationToken cancellationToken = default)
        {
            var document = await _documentRepository.GetDetailById(documentId);

            if (document is null)
                throw new KeyNotFoundException("El documento no existe o no está disponible.");

            if (document.folder_id != entity.folder_id)
                throw new ArgumentException("La ubicación del documento ha cambiado.");

            var folderPath = await _folderRepository.GetFolderPath(document.folder_id);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta no existe o no está disponible.");

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

            if (!effectivePermissions.Contains(LibraryPermissions.ManageDocument))
                throw new UnauthorizedAccessException("No tiene permisos para cargar nuevas versiones de este documento.");

            var documentName = entity.document_name.Trim();

            var fileSize = checked((uint)entity.content.Length);

            var versionUuid = Guid.NewGuid();

            var objectKey = await _storageService.Upload(versionUuid, entity.content, entity.content_type, cancellationToken);

            var now = DateTime.UtcNow;

            var documentVersion = new DocumentVersion
            {
                document_version_uuid = versionUuid,
                document_id = documentId,
                document_name = documentName,
                object_key = objectKey,
                content_type = entity.content_type,
                file_size = fileSize,
                created_by = userId,
                created_by_name = userName,
                created_at = now
            };

            var log = new Log
            {
                action = "Crear versión",
                module = "Biblioteca",
                description = $"Se cargó una nueva versión del documento '{document.document_name}'.",
                user_name = userLogin,
                created_at = now
            };

            try
            {
                await _documentRepository.CreateVersion(documentVersion, document.folder_id, log);
            }
            catch (Exception ex) when (ex is DuplicateNameException || ex is KeyNotFoundException || ex is ArgumentException)
            {
                try
                {
                    await _storageService.Delete(objectKey, CancellationToken.None);
                }
                catch
                {

                }

                throw;
            }

            return _mapper.Map<DocumentVersionDetailDto>(documentVersion);
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para enviar una versión específica a la papelera de reciclaje.
        /// </summary>
        /// <param name="documentVersionId">Type: int - Identificador de la versión</param>
        /// <param name="userId">Type: int - Identificador del usuario</param>
        /// <param name="roleId">Type: int - Identificador del rol autenticado</param>
        /// <param name="userLogin">Type: string - Usuario que realiza la eliminación</param>
        /// <param name="userName">Type: string? - Nombre completo del usuario</param>
        /// <returns>Type: int - Identificador del registro en papelera</returns>
        public async Task<int> DeleteVersion(int documentVersionId, int userId, int roleId, string userLogin, string? userName)
        {
            var documentVersion = await _documentRepository.GetVersionById(documentVersionId);

            if (documentVersion is null)
                throw new KeyNotFoundException("El documento o la versión solicitada no existe.");

            var document = documentVersion.document;

            var folderPath = await _folderRepository.GetFolderPath(document.folder_id);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta no existe o no está disponible.");

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

            if (!effectivePermissions.Contains(LibraryPermissions.ManageDocument))
                throw new UnauthorizedAccessException("No tiene permisos para eliminar versiones de este documento.");

            var now = DateTime.UtcNow;

            var expiresAt = now.AddDays(30);

            var log = new Log
            {
                action = "Eliminar versión",
                module = "Biblioteca",
                description = $"Se envió a la papelera la versión " +
                              $"{documentVersion.version_number} " +
                              $"del documento '{document.document_name}' " +
                              $"(ID versión: {documentVersionId}).",
                user_name = userLogin,
                created_at = now
            };

            return await _documentRepository.DeleteVersion(document.document_id, document.folder_id, documentVersionId, userId, userName, now, expiresAt, log);
        }
    }
}