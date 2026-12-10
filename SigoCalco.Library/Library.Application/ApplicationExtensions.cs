using Microsoft.Extensions.DependencyInjection;
using Library.Application.Interfaces;
using Library.Application.Services;
using Library.Domain.Validators;
using Library.Domain.Dtos;
using FluentValidation;

namespace Library.Application
{
    public static class ApplicationExtensions
    {
        public static IServiceCollection AddApplication(this IServiceCollection services)
        {
            services.AddScoped<IPermissionApplication, PermissionApplication>();
            services.AddScoped<IFolderApplication, FolderApplication>();
            services.AddScoped<IDocumentApplication, DocumentApplication>();
            services.AddScoped<ITrashApplication, TrashApplication>();
            services.AddScoped<ILogApplication, LogApplication>();

            services.AddScoped<IValidator<CreateFolderDto>, CreateFolderDtoValidator>();
            services.AddScoped<IValidator<UpdateFolderDto>, UpdateFolderDtoValidator>();
            services.AddScoped<IValidator<MoveFolderDto>, MoveFolderDtoValidator>();
            services.AddScoped<IValidator<CreateDocumentDto>, CreateDocumentDtoValidator>();

            return services;
        }
    }
}