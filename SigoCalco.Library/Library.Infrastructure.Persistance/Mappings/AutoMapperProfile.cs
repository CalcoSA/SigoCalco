using Library.Domain.Models;
using Library.Domain.Dtos;
using AutoMapper;

namespace Library.Infrastructure.Persistance.Mappings
{
    public class AutoMapperProfile : Profile
    {
        public AutoMapperProfile()
        {
            CreateMap<Permission, PermissionDto>();

            CreateMap<Folder, FolderDetailDto>(MemberList.None);

            CreateMap<FolderPermission, FolderPermissionDetailDto>()
                .ForMember(dest => dest.role_ids,
                    opt => opt.MapFrom(src => src.folderRolePermissions
                        .Select(x => x.role_id)));

            CreateMap<CreateDocumentDto, Document>(MemberList.None);

            CreateMap<DocumentVersion, DocumentDto>()
                .ForMember(dest => dest.document_uuid, opt => opt.MapFrom(src => src.document.document_uuid))
                .ForMember(dest => dest.folder_id, opt => opt.MapFrom(src => src.document.folder_id));

            CreateMap<DocumentVersion, DocumentVersionDetailDto>()
                .ForMember(dest => dest.format,
                    opt => opt.MapFrom(src => Path.GetExtension(src.document_name)
                        .TrimStart('.')
                        .ToLowerInvariant()));

            CreateMap<DocumentVersion, TrashedDocumentVersionDto>()
                .IncludeBase<DocumentVersion, DocumentVersionDetailDto>()
                .ForMember(dest => dest.trash_id, opt => opt.Ignore())
                .ForMember(dest => dest.expires_at, opt => opt.Ignore())
                .ForMember(dest => dest.status, opt => opt.Ignore());

            CreateMap<Document, DocumentDetailDto>()
                .ForMember(dest => dest.folder_name, opt => opt.Ignore())
                .ForMember(dest => dest.folder_path, opt => opt.Ignore())
                .ForMember(dest => dest.total_versions, opt => opt.Ignore())
                .ForMember(dest => dest.current_version_number, opt => opt.Ignore())
                .ForMember(dest => dest.trashed_versions, opt => opt.Ignore())
                .ForMember(dest => dest.versions,
                    opt => opt.MapFrom(src => src.documentVersions
                        .OrderByDescending(x => x.version_number)));

            CreateMap<Folder, TrashItemDto>(MemberList.None)
               .ForMember(dest => dest.type, opt => opt.MapFrom(src => "FOLDER"))
               .ForMember(dest => dest.uuid, opt => opt.MapFrom(src => src.folder_uuid))
               .ForMember(dest => dest.name, opt => opt.MapFrom(src => src.folder_name))
               .ForMember(dest => dest.location_name, opt => opt.MapFrom(src => src.parent_folder != null ? src.parent_folder.folder_name : null));

            CreateMap<Document, TrashItemDto>(MemberList.None)
                .ForMember(dest => dest.type, opt => opt.MapFrom(src => "DOCUMENT"))
                .ForMember(dest => dest.uuid, opt => opt.MapFrom(src => src.document_uuid))
                .ForMember(dest => dest.name, opt => opt.MapFrom(src => src.document_name))
                .ForMember(dest => dest.location_name, opt => opt.MapFrom(src => src.folder.folder_name));

            CreateMap<DocumentVersion, TrashItemDto>(MemberList.None)
                .ForMember(dest => dest.type, opt => opt.MapFrom(src => "DOCUMENT_VERSION"))
                .ForMember(dest => dest.uuid, opt => opt.MapFrom(src => src.document_version_uuid))
                .ForMember(dest => dest.name, opt => opt.MapFrom(src => src.document_name))
                .ForMember(dest => dest.document_name, opt => opt.MapFrom(src => src.document.document_name))
                .ForMember(dest => dest.folder_id, opt => opt.MapFrom(src => src.document.folder_id))
                .ForMember(dest => dest.location_name, opt => opt.MapFrom(src => src.document.folder.folder_name))
                .ForMember(dest => dest.format,
                    opt => opt.MapFrom(src => Path.GetExtension(src.document_name)
                        .TrimStart('.')
                        .ToLowerInvariant()));

            CreateMap<Log, LogDto>()
                .ForMember(dest => dest.created_at, opt => opt.MapFrom(src => DateTime.SpecifyKind(src.created_at, DateTimeKind.Utc)));

            CreateMap<Permission, PermissionRolesDto>()
                .ForMember(dest => dest.role_ids,
                    opt => opt.MapFrom(src => src.rolePermissions
                        .Select(x => x.role_id)
                        .Distinct()
                        .OrderBy(x => x)));
        }
    }
}