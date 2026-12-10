using Library.Domain.Dtos;
using FluentValidation;

namespace Library.Domain.Validators
{
    public class MoveFolderDtoValidator : AbstractValidator<MoveFolderDto>
    {
        public MoveFolderDtoValidator()
        {
            RuleFor(x => x.parent_folder_id)
                .GreaterThan(0)
                .WithMessage("Debe seleccionar una carpeta de destino válida.");
        }
    }
}