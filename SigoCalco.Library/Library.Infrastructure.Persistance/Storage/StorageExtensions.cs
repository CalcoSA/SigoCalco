using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Library.Domain.Interfaces;
using Amazon.Runtime;
using Amazon.S3;

namespace Library.Infrastructure.Persistance.Storage
{
    public static class StorageExtensions
    {
        public static IServiceCollection AddStorage(this IServiceCollection services, IConfiguration configuration)
        {
            var serviceUrl = configuration["Storage:ServiceUrl"];
            var bucketName = configuration["Storage:BucketName"];
            var prefix = configuration["Storage:Prefix"];
            var accessKey = configuration["Storage:AccessKey"];
            var secretKey = configuration["Storage:SecretKey"];

            if (string.IsNullOrWhiteSpace(serviceUrl) || string.IsNullOrWhiteSpace(bucketName) || string.IsNullOrWhiteSpace(prefix) || string.IsNullOrWhiteSpace(accessKey) || string.IsNullOrWhiteSpace(secretKey))
            {
                throw new InvalidOperationException("No se encontró la configuración completa de Storage.");
            }

            if (serviceUrl != "https://storage.googleapis.com")
            {
                throw new InvalidOperationException("El endpoint de Google Cloud Storage no es válido.");
            }

            services.AddSingleton<IAmazonS3>(_ =>
            {
                var credentials = new BasicAWSCredentials(accessKey, secretKey);

                var config = new AmazonS3Config
                {
                    ServiceURL = serviceUrl,
                    ForcePathStyle = true,
                    AuthenticationRegion = "us-east-1",
                    RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                    ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
                };

                return new AmazonS3Client(credentials, config);
            });

            services.AddScoped<IStorageService, GoogleCloudStorageService>();

            return services;
        }
    }
}