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
            long maxBytes = storageOptions.Value.MaxFileSizeBytes + 1024 * 1024; // rezerva 1 MB na multipart hlavičky

            var bodySizeFeature = context.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (bodySizeFeature is { IsReadOnly: false })
                bodySizeFeature.MaxRequestBodySize = maxBytes;

            var formFeature = context.HttpContext.Features.Get<IFormFeature>();
            if (formFeature is null)
                context.HttpContext.Features.Set<IFormFeature>(new FormFeature(context.HttpContext.Request, new FormOptions { MultipartBodyLengthLimit = maxBytes }));
        }

        public void OnResourceExecuted(ResourceExecutedContext context) {}
    }
}