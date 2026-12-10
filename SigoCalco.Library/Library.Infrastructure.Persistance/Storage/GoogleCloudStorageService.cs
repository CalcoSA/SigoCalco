using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using Library.Domain.Interfaces;
using Amazon.S3.Model;
using Amazon.S3;

namespace Library.Infrastructure.Persistance.Storage
{
    public class GoogleCloudStorageService : IStorageService
    {
        private readonly IAmazonS3 _client;
        private readonly string _bucketName;
        private readonly string _prefix;

        public GoogleCloudStorageService(IAmazonS3 client, IConfiguration configuration)
        {
            _client = client;

            _bucketName = configuration["Storage:BucketName"]
                ?? throw new InvalidOperationException( "No se configuró Storage:BucketName.");

            _prefix = configuration["Storage:Prefix"]?.Trim('/')
                ?? throw new InvalidOperationException("No se configuró Storage:Prefix.");

            if (string.IsNullOrWhiteSpace(_bucketName) || string.IsNullOrWhiteSpace(_prefix))
            {
                throw new InvalidOperationException("La configuración del almacenamiento no es válida.");
            }
        }

        /// <summary>
        /// Método que permite almacenar el archivo físico de una versión de documento en Google Cloud Storage.
        /// </summary>
        /// <param name="versionUuid">Type: Guid - Identificador único de la versión del documento</param>
        /// <param name="content">Type: Stream - Contenido del archivo a almacenar</param>
        /// <param name="contentType">Type: string - Tipo MIME del archivo</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token para cancelar la operación</param>
        /// <returns>Type: string - Identificador del objeto almacenado</returns>
        public async Task<string> Upload(Guid versionUuid, Stream content, string contentType, CancellationToken cancellationToken = default)
        {
            if (versionUuid == Guid.Empty)
                throw new ArgumentException("El identificador de la versión no es válido.");

            if (!content.CanRead || !content.CanSeek || content.Length == 0)
                throw new ArgumentException("El contenido del archivo no es válido.");

            var objectKey = $"{_prefix}/documents/{versionUuid:D}";

            content.Position = 0;

            var checksum = Convert.ToBase64String(await MD5.HashDataAsync(content, cancellationToken));

            content.Position = 0;

            var request = new PutObjectRequest
            {
                BucketName = _bucketName,
                Key = objectKey,
                InputStream = content,
                ContentType = contentType,
                MD5Digest = checksum,
                AutoCloseStream = false,
                UseChunkEncoding = false
            };

            await _client.PutObjectAsync(request, cancellationToken);

            return objectKey;
        }

        /// <summary>
        /// Método que permite recuperar el archivo físico almacenado en Google Cloud Storage.
        /// </summary>
        /// <param name="objectKey">Type: string - Identificador del objeto almacenado</param>
        /// <param name="destination">Type: Stream - Flujo de destino donde se copiará el archivo recuperado</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token para cancelar la operación</param>
        /// <returns>Type: void - Resultado de la ejecución del proceso de descarga</returns>
        public async Task Download(string objectKey, Stream destination, CancellationToken cancellationToken = default)
        {
            ValidateObjectKey(objectKey);

            var request = new GetObjectRequest
            {
                BucketName = _bucketName,
                Key = objectKey
            };

            using var response = await _client.GetObjectAsync(request, cancellationToken);

            await response.ResponseStream.CopyToAsync(destination, cancellationToken);
        }

        /// <summary>
        /// Método que permite eliminar un archivo almacenado en Google Cloud Storage.
        /// </summary>
        /// <param name="objectKey">Type: string - Identificador del objeto almacenado</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token para cancelar la operación</param>
        /// <returns>Type: void - Resultado de la ejecución del proceso de eliminación</returns>
        public async Task Delete(string objectKey, CancellationToken cancellationToken = default)
        {
            ValidateObjectKey(objectKey);

            var request = new DeleteObjectRequest
            {
                BucketName = _bucketName,
                Key = objectKey
            };

            await _client.DeleteObjectAsync(request, cancellationToken);
        }

        /// <summary>
        /// Método que valida que el identificador del objeto corresponda a un documento perteneciente al almacenamiento configurado para Library.
        /// </summary>
        /// <param name="objectKey">Type: string - Identificador del objeto a validar</param>
        /// <returns>Type: void - Resultado de la ejecución del proceso de validación</returns>
        private void ValidateObjectKey(string objectKey)
        {
            var expectedPrefix = $"{_prefix}/documents/";

            if (string.IsNullOrWhiteSpace(objectKey) || !objectKey.StartsWith(expectedPrefix, StringComparison.Ordinal) || !Guid.TryParseExact(objectKey[expectedPrefix.Length..], "D", out var id) || id == Guid.Empty)
            {
                throw new ArgumentException("El identificador del objeto no es válido.");
            }
        }
    }
}