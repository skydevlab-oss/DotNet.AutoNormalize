using System;
using System.Threading.Tasks;
using DotNet.AutoNormalize.Abstractions;
using DotNet.AutoNormalize.Core.Engine;
using Microsoft.AspNetCore.Http;

namespace DotNet.AutoNormalize.AspNetCore.Filters;

/// <summary>
/// Minimal API endpoint filter that normalizes scalar string arguments and non-JSON objects before endpoint execution.
/// </summary>
public sealed class AutoNormalizeEndpointFilter : IEndpointFilter
{
    private readonly IAutoNormalizer _normalizer;
    private readonly StringNormalizerPipeline _pipeline;

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoNormalizeEndpointFilter"/> class.
    /// </summary>
    /// <param name="normalizer">The auto normalizer service.</param>
    public AutoNormalizeEndpointFilter(IAutoNormalizer normalizer)
    {
        _normalizer = normalizer ?? throw new ArgumentNullException(nameof(normalizer));
        if (normalizer is AutoNormalizer concrete)
        {
            _pipeline = concrete.Pipeline;
        }
        else
        {
            _pipeline = new StringNormalizerPipeline(new Core.AutoNormalizeOptions());
        }
    }

    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));

        if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<DoNotNormalizeAttribute>() is not null)
        {
            return await next(context).ConfigureAwait(false);
        }

        var arguments = context.Arguments;
        for (int i = 0; i < arguments.Count; i++)
        {
            object? arg = arguments[i];
            if (arg is null)
            {
                continue;
            }

            if (arg is string str)
            {
                var normContext = new NormalizationContext
                {
                    Services = context.HttpContext.RequestServices
                };
                arguments[i] = _pipeline.Normalize(str, normContext);
            }
            else if (ShouldNormalizeComplexArgument(arg))
            {
                Type argType = arg.GetType();
                var normContext = new NormalizationContext
                {
                    TargetType = argType,
                    Services = context.HttpContext.RequestServices
                };
                _normalizer.Normalize(arg, argType, normContext);
            }
        }

        return await next(context).ConfigureAwait(false);
    }

    private static bool ShouldNormalizeComplexArgument(object arg)
    {
        if (arg is HttpContext or HttpRequest or HttpResponse or IFormFile or IFormFileCollection
            or System.IO.Stream or System.Security.Claims.ClaimsPrincipal)
        {
            return false;
        }

        Type argType = arg.GetType();
        if (argType.IsPrimitive || argType.IsEnum || argType.IsValueType)
        {
            return false;
        }

        string? fullName = argType.FullName;
        if (fullName is not null &&
            (fullName.StartsWith("System.", StringComparison.Ordinal) ||
             fullName.StartsWith("Microsoft.", StringComparison.Ordinal)))
        {
            return false;
        }

        return true;
    }
}
