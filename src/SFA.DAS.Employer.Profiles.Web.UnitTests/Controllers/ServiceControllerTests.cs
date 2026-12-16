using System.Security.Claims;
using AutoFixture.NUnit3;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Configuration;
using Moq;
using Newtonsoft.Json;
using SFA.DAS.Employer.Profiles.Application.EmployerAccount;
using SFA.DAS.Employer.Profiles.Domain.Employers;
using SFA.DAS.Employer.Profiles.Web.Controllers;
using SFA.DAS.Employer.Profiles.Web.Infrastructure;
using SFA.DAS.Employer.Profiles.Web.Models;
using SFA.DAS.GovUK.Auth.Employer;
using SFA.DAS.GovUK.Auth.Models;
using SFA.DAS.GovUK.Auth.Services;
using SFA.DAS.Testing.AutoFixture;
using EmployerClaims = SFA.DAS.Employer.Profiles.Web.Infrastructure.EmployerClaims;

namespace SFA.DAS.Employer.Profiles.Web.UnitTests.Controllers;

public class ServiceControllerTests
{
    [Test, MoqAutoData]
    public void Then_When_SigningOut_The_View_Is_Returned_With_Model(
        [Frozen] Mock<IConfiguration> configuration, 
        [Greedy] ServiceController controller)
    {
        configuration.Setup(x => x["ResourceEnvironmentName"]).Returns("test");

        var actual = controller.SignedOut() as ViewResult;

        actual.Should().NotBeNull();
        var actualModel = actual?.Model as SignedOutViewModel;
        actualModel?.ServiceLink.Should().Be("https://accounts.test-eas.apprenticeships.education.gov.uk");
    }

    [Test, MoqAutoData]
    public async Task Then_The_Stub_Auth_Is_Created_When_Not_Prod(
        ClaimsPrincipal claimsPrincipal,
        [Frozen] Mock<IUrlHelperFactory> urlHelperFactory,
        [Frozen] Mock<IAuthenticationService> authService,
        [Frozen] Mock<IConfiguration> configuration,
        [Frozen] Mock<IStubAuthenticationService> stubAuthService,
        [Greedy] ServiceController controller)
    {
        var model = new StubAuthenticationViewModel
        {
            Email = "test@test.com",
            ReturnUrl = "/"
        };

        configuration.Setup(x => x["ResourceEnvironmentName"]).Returns("test");
        stubAuthService.Setup(x => x.GetStubSignInClaims(model)).ReturnsAsync(new StubSignInResult { Principal = claimsPrincipal });
        
        var httpContext = new DefaultHttpContext();
        
        var httpContextRequestServices = new Mock<IServiceProvider>();
        httpContextRequestServices.Setup(x => x.GetService(typeof(IAuthenticationService))).Returns(authService.Object);
        httpContextRequestServices.Setup(x => x.GetService(typeof(IUrlHelperFactory))).Returns(urlHelperFactory.Object);
        httpContext.RequestServices = httpContextRequestServices.Object;
        
        var controllerContext = new ControllerContext { HttpContext = httpContext };
        controller.ControllerContext = controllerContext;

        var actual = await controller.AccountDetails(model) as RedirectToRouteResult;

        actual.RouteName.Should().Be(RouteNames.StubSignedIn);
        stubAuthService.Verify(x=>x.GetStubSignInClaims(model), Times.Once);
        authService.Verify(x=>x.SignInAsync(httpContext, CookieAuthenticationDefaults.AuthenticationScheme, claimsPrincipal, It.IsAny<AuthenticationProperties?>()), Times.Once);
    }
    
    [Test, MoqAutoData]
    public async Task Then_The_Stub_Auth_Is_Not_Created_When_Prod(
        [Frozen] Mock<IAuthenticationService> authService,
        [Frozen] Mock<IConfiguration> configuration,
        [Frozen] Mock<IStubAuthenticationService> stubAuthService,
        [Greedy] ServiceController controller)
    {
        var model = new StubAuthenticationViewModel
        {
            Email = "test@test.com",
            ReturnUrl = "/"
        };

        configuration.Setup(x => x["ResourceEnvironmentName"]).Returns("prd");
        var httpContext = new DefaultHttpContext();
        
        var httpContextRequestServices = new Mock<IServiceProvider>();
        httpContextRequestServices.Setup(x => x.GetService(typeof(IAuthenticationService))).Returns(authService.Object);
        var controllerContext = new ControllerContext { HttpContext = httpContext };
        controller.ControllerContext = controllerContext;
        
        var actual = await controller.AccountDetails(model) as NotFoundResult;

        actual.Should().NotBeNull();
        stubAuthService.Verify(x=>x.GetStubSignInClaims(It.IsAny<StubAuthenticationViewModel>()), Times.Never);
        authService.Verify(x=>x.SignInAsync(httpContext, CookieAuthenticationDefaults.AuthenticationScheme, It.IsAny<ClaimsPrincipal>(), It.IsAny<AuthenticationProperties?>()), Times.Never);
    }
    
    [Test, MoqAutoData]
    public async Task Then_The_Stub_Auth_Details_Are_Not_Returned_When_Prod(
        string returnUrl,
        [Frozen] Mock<IConfiguration> configuration,
        [Frozen] Mock<IStubAuthenticationService> stubAuthService,
        [Greedy] ServiceController controller)
    {
        configuration.Setup(x => x["ResourceEnvironmentName"]).Returns("prd");
        
        var actual = await controller.StubSignedIn(returnUrl) as NotFoundResult;

        actual.Should().NotBeNull();
    }
    
    [Test, MoqAutoData]
    public async Task Then_The_Stub_Auth_Details_Are_Returned_When_Not_Prod(
        string emailClaimValue,
        string nameClaimValue,
        string returnUrl, 
        EmployerUserAccountItem employerIdentifier,
        [Frozen] Mock<IAccountClaimsService> associatedAccountsService,
        [Frozen] Mock<IConfiguration> configuration,
        [Frozen] Mock<IStubAuthenticationService> stubAuthService,
        [Greedy] ServiceController controller)
    {
        configuration.Setup(x => x["ResourceEnvironmentName"]).Returns("test");
        var httpContext = new DefaultHttpContext();
        var emailClaim = new Claim(ClaimTypes.Email, emailClaimValue);
        var nameClaim = new Claim(ClaimTypes.NameIdentifier, nameClaimValue);
        var claimsPrinciple = new ClaimsPrincipal([
            new ClaimsIdentity([
            emailClaim, 
            nameClaim
            ])
        ]);
        
        httpContext.User = claimsPrinciple;
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext
        };

        var employerAccounts = new List<EmployerUserAccountItem> { employerIdentifier };
        associatedAccountsService.Setup(x => x.GetAssociatedAccounts(false))
            .ReturnsAsync(employerAccounts.ToDictionary(x => x.AccountId))
            .Verifiable();
        
        var actual = await controller.StubSignedIn(returnUrl) as ViewResult;

        actual.Should().NotBeNull();
        var actualModel = actual.Model as AccountStubViewModel;
        actualModel.Should().NotBeNull();
        actualModel.Email.Should().Be(emailClaimValue);
        actualModel.Id.Should().Be(nameClaimValue);
        actualModel.ReturnUrl.Should().Be(returnUrl);
        actualModel.Accounts.Should().BeEquivalentTo(employerAccounts);
        
        associatedAccountsService.Verify(x=> x.GetAssociatedAccounts(false), Times.Once);
    }
    
    [Test, MoqAutoData]
    public void Then_The_Get_For_Entering_Stub_Auth_Details_Is_Returned_When_Not_Prod(
        string returnUrl, 
        [Frozen] Mock<IConfiguration> configuration,
        [Frozen] Mock<IStubAuthenticationService> stubAuthService,
        [Greedy] ServiceController controller)
    {
        configuration.Setup(x => x["ResourceEnvironmentName"]).Returns("test");
        
        var actual = controller.AccountDetails(returnUrl) as ViewResult;

        actual.Should().NotBeNull();
        var actualModel = actual.Model as StubAuthenticationViewModel;
        actualModel.ReturnUrl.Should().Be(returnUrl);
    }
    
    [Test, MoqAutoData]
    public void Then_The_Get_For_Entering_Stub_Auth_Details_Is_Not_Returned_When_Prod(
        string returnUrl, 
        [Frozen] Mock<IConfiguration> configuration,
        [Frozen] Mock<IStubAuthenticationService> stubAuthService,
        [Greedy] ServiceController controller)
    {
        configuration.Setup(x => x["ResourceEnvironmentName"]).Returns("prd");
        
        var actual = controller.AccountDetails(returnUrl) as NotFoundResult;

        actual.Should().NotBeNull();
    }
}