using BackendProjectTemplate.Application.ReferenceData.Features.GetCurrencies;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.WebAPI.Features.ReferenceData.Currencies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shouldly;
using System.Reflection;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.ReferenceData.Currencies;

public sealed class When_GettingCurrencies_WithRecognizedCurrencies_Should
{
    [Fact]
    public async Task ReturnTheDirectoryBehindTheActiveSessionPolicy()
    {
        var currency = Currency.Create("XOF", "West African CFA franc", true);
        var repository = Substitute.For<IReadRepository<Currency>>();
        repository.ListAsync(Arg.Any<ISpecification<Currency>>(), Arg.Any<CancellationToken>())
            .Returns([currency]);
        var sut = new CurrenciesController(new GetCurrenciesHandler(repository));

        var result = await sut.Handle(CancellationToken.None);

        var ok = result.Result.ShouldBeOfType<OkObjectResult>();
        ok.Value.ShouldBeAssignableTo<IReadOnlyList<GetCurrenciesResponse>>()!
            .ShouldBe([new GetCurrenciesResponse(currency.Id, "XOF", "West African CFA franc", 0, true)]);
        typeof(CurrenciesController).GetCustomAttribute<AllowAnonymousAttribute>().ShouldBeNull();
        typeof(CurrenciesController).GetCustomAttribute<AuthorizeAttribute>()!.Policy
            .ShouldBe(AuthorizationPolicyNames.RequireActiveSession);
    }
}
