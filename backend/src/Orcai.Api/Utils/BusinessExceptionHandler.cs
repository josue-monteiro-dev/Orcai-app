using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Orcai.Domain;
namespace Orcai.Api.Utils;

public sealed class BusinessExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var message = exception switch
        {
            BusinessRuleException => exception.Message,
            DbUpdateConcurrencyException => "Este registro mudou em outra sessão. Atualize a página e tente novamente.",
            _ => null
        };
        if (message == null) return false;
        context.Response.StatusCode = 409;
        await Results.Problem(detail: message, statusCode: 409).ExecuteAsync(context);
        return true;
    }
}
