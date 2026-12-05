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
        /// Método que permite cargar el archivo físico de una
        /// versión de documento en Google Cloud Storage.
        /// </summary>
        /// <returns>Type: string - Identificador del objeto almacenado.</returns>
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
        /// Método que permite recuperar un archivo almacenado
        /// en Google Cloud Storage.
        /// </summary>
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
        /// Método que permite eliminar un objeto del bucket.
        /// </summary>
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
        /// Valida que el objeto pertenezca al almacenamiento
        /// correspondiente al ambiente de Library.
        /// </summary>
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