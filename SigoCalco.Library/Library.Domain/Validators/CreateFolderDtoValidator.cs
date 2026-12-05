using Library.Domain.Dtos;
using FluentValidation;

namespace Library.Domain.Validators
{
    public class CreateFolderDtoValidator : AbstractValidator<CreateFolderDto>
    {
        public CreateFolderDtoValidator()
        {
            RuleFor(x => x.folder_name)
                .NotEmpty()
                .WithMessage("El nombre de la carpeta es obligatorio.")
                .MaximumLength(150)
                .WithMessage("El nombre no puede superar los 150 caracteres.");

            RuleFor(x => x.parent_folder_id)
                .GreaterThan(0)
                .WithMessage("El identificador de la carpeta padre no es válido.");

            RuleFor(x => x.permissions)
                .NotNull()
                .WithMessage("La lista de permisos no puede ser nula.")
                .Must(x => x == null || (x.All(p => p != null) && x.Select(p => p.permission_id).Distinct().Count() == x.Count))
                .WithMessage("No se permiten permisos duplicados o nulos.");

            RuleForEach(x => x.permissions)
                .NotNull()
                .WithMessage("La configuración del permiso no puede ser nula.")
                .ChildRules(permission =>
                {
                    permission.RuleFor(x => x.permission_id)
                        .GreaterThan(0)
                        .WithMessage("El identificador del permiso no es válido.");

                    permission.RuleFor(x => x.access_mode)
                        .Must(x => x is "INHERIT" or "ALL" or "SELECTED" or "NONE")
                        .WithMessage("La modalidad de acceso no es válida.");

                    permission.RuleFor(x => x.role_ids)
                        .NotNull()
                        .WithMessage("La lista de roles no puede ser nula.");

                    permission.RuleForEach(x => x.role_ids)
                        .GreaterThan(0)
                        .WithMessage("El identificador del rol no es válido.");

                    permission.RuleFor(x => x.role_ids)
                        .Must(x => x == null || x.Distinct().Count() == x.Count)
                        .WithMessage("No se permiten roles duplicados.");

                    permission.When(x => x.access_mode == "SELECTED", () =>
                    {
                        permission.RuleFor(x => x.role_ids)
                            .NotEmpty()
                            .WithMessage("Debe seleccionar al menos un rol.");
                    });

                    permission.When(x => x.access_mode is "INHERIT" or "ALL" or "NONE", () =>
                    {
                        permission.RuleFor(x => x.role_ids)
                            .Empty()
                            .WithMessage("No debe seleccionar roles para esta modalidad de acceso.");
                    });
                });
        }
    }
}