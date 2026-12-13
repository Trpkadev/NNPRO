using Backend.Configuration;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace Backend.Extensions;

[AttributeUsage(AttributeTargets.Method)]
public sealed class FileUploadSizeLimitAttribute : Attribute, IFilterFactory {
    public bool IsReusable => true;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider) => new Filter(serviceProvider.GetRequiredService<IOptions<FileStorageOptions>>());

    private sealed class Filter(IOptions<FileStorageOptions> storageOptions) : IResourceFilter {
        public void OnResourceExecuting(ResourceExecutingContext context)
        {
            long maxBytes = storageOptions.Value.MaxFileSizeBytes + 1024 * 1024; // 1MB reserve for multipart headers

            var bodySizeFeature = context.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (bodySizeFeature is { IsReadOnly: false })
                bodySizeFeature.MaxRequestBodySize = maxBytes;
        }

        public void OnResourceExecuted(ResourceExecutedContext context) {}
    }
}