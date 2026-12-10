using Library.Domain.Dtos;
using FluentValidation;

namespace Library.Domain.Validators
{
    public class CreateDocumentDtoValidator : AbstractValidator<CreateDocumentDto>
    {
        public CreateDocumentDtoValidator()
        {
            RuleFor(x => x.folder_id)
                .GreaterThan(0)
                .WithMessage("Debe seleccionar una carpeta válida.");

            RuleFor(x => x.document_name)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithMessage("El nombre del documento es obligatorio.")
                .MaximumLength(255)
                .WithMessage("El nombre del documento no puede superar los 255 caracteres.")
                .Must(x => !x.Any(char.IsControl) && !x.Contains('/') && !x.Contains('\\'))
                .WithMessage("El nombre del documento contiene caracteres no válidos.");

            RuleFor(x => x.content_type)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithMessage("El tipo de contenido del documento es obligatorio.")
                .MaximumLength(150)
                .WithMessage("El tipo de contenido no puede superar los 150 caracteres.")
                .Must(x => !x.Any(char.IsControl))
                .WithMessage("El tipo de contenido no es válido.");

            RuleFor(x => x.content)
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .WithMessage("Debe seleccionar un archivo.")
                .Must(x => x.CanRead && x.CanSeek)
                .WithMessage("El contenido del archivo no es válido.")
                .Must(x => x.Length > 0)
                .WithMessage("El archivo no puede estar vacío.")
                .Must(x => x.Length <= uint.MaxValue)
                .WithMessage("El tamaño del archivo supera el límite permitido por el almacenamiento de metadatos.");
        }
    }
}