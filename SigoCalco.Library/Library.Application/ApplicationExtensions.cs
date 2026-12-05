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

            services.AddScoped<IValidator<CreateFolderDto>, CreateFolderDtoValidator>();

            return services;
        }
    }
}