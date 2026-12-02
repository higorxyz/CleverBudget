using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace CleverBudget.Api.Filters;

/// <summary>
/// Valida automaticamente os argumentos das actions que têm um <see cref="IValidator{T}"/> registrado.
/// Substitui o pacote FluentValidation.AspNetCore (descontinuado) e responde no mesmo formato
/// <c>ValidationProblemDetails</c> usado pelo restante da API.
/// </summary>
public sealed class FluentValidationFilter : IAsyncActionFilter
{
    private readonly IServiceProvider _services;
    private readonly IOptions<ApiBehaviorOptions> _apiBehavior;

    public FluentValidationFilter(IServiceProvider services, IOptions<ApiBehaviorOptions> apiBehavior)
    {
        _services = services;
        _apiBehavior = apiBehavior;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (_services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var result = await validator.ValidateAsync(
                new ValidationContext<object>(argument),
                context.HttpContext.RequestAborted);

            foreach (var error in result.Errors)
            {
                context.ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }
        }

        if (!context.ModelState.IsValid)
        {
            context.Result = _apiBehavior.Value.InvalidModelStateResponseFactory(context);
            return;
        }

        await next();
    }
}
