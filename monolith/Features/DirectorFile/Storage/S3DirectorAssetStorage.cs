using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;

namespace LooselyCoupledMonolith.Features.DirectorFile.Storage;

public sealed class S3DirectorAssetStorage : IDirectorAssetStorage, IDisposable
{
    private readonly IAmazonS3 s3Client;
    private readonly string bucketName;
    private readonly Protocol presignProtocol;
    private readonly SemaphoreSlim bucketLock = new(1, 1);
    private bool bucketReady;

    public S3DirectorAssetStorage(S3DirectorAssetStorageOptions options)
        : this(CreateClient(options), options.BucketName,
            options.EndpointUrl?.StartsWith("http://", StringComparison.OrdinalIgnoreCase) == true
                ? Protocol.HTTP : Protocol.HTTPS)
    {
    }

    internal S3DirectorAssetStorage(IAmazonS3 s3Client, string bucketName,
        Protocol presignProtocol = Protocol.HTTPS)
    {
        this.s3Client = s3Client;
        this.bucketName = string.IsNullOrWhiteSpace(bucketName)
            ? throw new InvalidOperationException("DirectorProjects:S3:BucketName is not configured.")
            : bucketName;
        this.presignProtocol = presignProtocol;
    }

    public async Task UploadAsync(string storageKey, Stream content, CancellationToken ct)
    {
        await EnsureBucketAsync(ct);

        await s3Client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = bucketName,
            Key = storageKey,
            InputStream = content
        }, ct);
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct)
    {
        await EnsureBucketAsync(ct);

        try
        {
            var response = await s3Client.GetObjectAsync(bucketName, storageKey, ct);
            return new S3ObjectReadStream(response);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new FileNotFoundException("S3 object not found.", storageKey, exception);
        }
    }

    public async Task DeleteAsync(string storageKey, CancellationToken ct)
    {
        await EnsureBucketAsync(ct);

        await s3Client.DeleteObjectAsync(new DeleteObjectRequest
        {
            BucketName = bucketName,
            Key = storageKey
        }, ct);
    }

    public Task<string?> GetPresignedUploadUrlAsync(string storageKey, TimeSpan expiry, CancellationToken ct)
    {
        var url = s3Client.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = bucketName,
            Key = storageKey,
            Verb = HttpVerb.PUT,
            Expires = DateTime.UtcNow.Add(expiry),
            Protocol = presignProtocol
        });

        return Task.FromResult<string?>(url);
    }

    public Task<string?> GetPresignedDownloadUrlAsync(string storageKey, TimeSpan expiry, CancellationToken ct)
    {
        var url = s3Client.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = bucketName,
            Key = storageKey,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.Add(expiry),
            Protocol = presignProtocol
        });

        return Task.FromResult<string?>(url);
    }

    public void Dispose()
    {
        bucketLock.Dispose();
        s3Client.Dispose();
    }

    private async Task EnsureBucketAsync(CancellationToken ct)
    {
        if (bucketReady)
        {
            return;
        }

        await bucketLock.WaitAsync(ct);
        try
        {
            if (bucketReady)
            {
                return;
            }

            if (!await AmazonS3Util.DoesS3BucketExistV2Async(s3Client, bucketName))
            {
                await s3Client.PutBucketAsync(new PutBucketRequest
                {
                    BucketName = bucketName
                }, ct);
            }

            bucketReady = true;
        }
        finally
        {
            bucketLock.Release();
        }
    }

    private static AmazonS3Client CreateClient(S3DirectorAssetStorageOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.EndpointUrl))
        {
            throw new InvalidOperationException("DirectorProjects:S3:EndpointUrl is not configured.");
        }

        return new AmazonS3Client(
            new BasicAWSCredentials(options.AccessKey, options.SecretKey),
            new AmazonS3Config
            {
                ServiceURL = options.EndpointUrl,
                ForcePathStyle = options.ForcePathStyle,
                AuthenticationRegion = string.IsNullOrWhiteSpace(options.Region)
                    ? RegionEndpoint.USEast1.SystemName
                    : options.Region
            });
    }

    private sealed class S3ObjectReadStream(GetObjectResponse response) : Stream
    {
        private readonly Stream inner = response.ResponseStream;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) =>
            inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) =>
            inner.Seek(offset, origin);

        public override void SetLength(long value) =>
            throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                response.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
