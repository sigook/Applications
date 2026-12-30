using Covenant.Api.Authorization;
using Covenant.Api.HealthChecks;
using Covenant.Api.Utils;
using Covenant.Common.Configuration;
using Covenant.Common.Entities;
using Covenant.Common.Entities.Identity;
using Covenant.Common.Interfaces;
using Covenant.Common.Interfaces.Accounting;
using Covenant.Common.Interfaces.Adapters;
using Covenant.Common.Interfaces.Identity;
using Covenant.Common.Interfaces.Storage;
using Covenant.Common.Models;
using Covenant.Common.Repositories.Accounting.Deductions;
using Covenant.Common.Repositories.Accounting.Invoices;
using Covenant.Common.Repositories.Accounting.PayStubs;
using Covenant.Common.Repositories.Accounting.Subcontractors;
using Covenant.Common.Repositories.Agencies;
using Covenant.Common.Repositories.Candidates;
using Covenant.Common.Repositories.Chats;
using Covenant.Common.Repositories.Companies;
using Covenant.Common.Repositories.Notifications;
using Covenant.Common.Repositories.Requests;
using Covenant.Common.Repositories.Workers;
using Covenant.Common.Repositories;
using Covenant.Common.Repositories.Identity;
using Covenant.Core.BL.Adapters;
using Covenant.Api.Consumers;
using Covenant.Core.BL.Interfaces.Accounting.Deductions;
using Covenant.Core.BL.Interfaces.Accounting.Invoices;
using Covenant.Core.BL.Interfaces.Accounting.PayStubs;
using Covenant.Core.BL.Interfaces.Accounting;
using Covenant.Core.BL.Interfaces.Agencies;
using Covenant.Core.BL.Interfaces.Candidates;
using Covenant.Core.BL.Interfaces.Chats;
using Covenant.Core.BL.Interfaces.Chats.Tools;
using Covenant.Core.BL.Interfaces.Companies;
using Covenant.Core.BL.Interfaces.Locations;
using Covenant.Core.BL.Interfaces.Notifications;
using Covenant.Core.BL.Interfaces.Requests;
using Covenant.Core.BL.Interfaces.Sales;
using Covenant.Core.BL.Interfaces.Shared;
using Covenant.Core.BL.Interfaces.Workers;
using Covenant.Core.BL.Services.Accounting.Deductions;
using Covenant.Core.BL.Services.Accounting.PayStubs;
using Covenant.Core.BL.Services.Agencies;
using Covenant.Core.BL.Services.Candidates;
using Covenant.Core.BL.Services.Chats;
using Covenant.Core.BL.Services.Chats.Tools;
using Covenant.Core.BL.Services.Companies;
using Covenant.Core.BL.Services.Locations;
using Covenant.Core.BL.Services.Notifications;
using Covenant.Core.BL.Services.Requests;
using Covenant.Core.BL.Services.Sales;
using Covenant.Core.BL.Services.Shared;
using Covenant.Core.BL.Services.Workers;
using Covenant.Core.BL.Services.Accounting;
using Covenant.Core.BL.Services.Accounting.Invoices;
using Covenant.Core.BL.Services.Identity;
using Covenant.Infrastructure.Contexts;
using Covenant.Infrastructure.Repositories.Accounting.Deductions;
using Covenant.Infrastructure.Repositories.Accounting.Invoices;
using Covenant.Infrastructure.Repositories.Accounting.PayStubs;
using Covenant.Infrastructure.Repositories.Accounting.Subcontractors;
using Covenant.Infrastructure.Repositories.Agencies;
using Covenant.Infrastructure.Repositories.Candidates;
using Covenant.Infrastructure.Repositories.Chats;
using Covenant.Infrastructure.Repositories.Companies;
using Covenant.Infrastructure.Repositories.Notifications;
using Covenant.Infrastructure.Repositories.Requests;
using Covenant.Infrastructure.Repositories.Workers;
using Covenant.Infrastructure.Repositories;
using Covenant.Infrastructure.Repositories.Identity;
using Covenant.Infrastructure.Services;
using Covenant.Infrastructure.Services.Chats;
using Covenant.Infrastructure.Services.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Globalization;
using Covenant.Core.BL.Interfaces.Chats.Tools.Candidates;
using Covenant.Core.BL.Interfaces.Chats.Tools.Companies;
using Covenant.Core.BL.Services.Chats.Tools.Candidates;
using Covenant.Core.BL.Services.Chats.Tools.Companies;

namespace Covenant.Api.Configuration;

public static class ApiServicesConfiguration
{
    public const string EnUsCulture = "en-US";
    public const string EsCulture = "es";
    public const string FrCulture = "fr";
    public const string IdentityConnection = "IdentityConnection";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddRepositories()
        {
            services.AddScoped<IInvoiceRepository, InvoiceRepository>();
            services.AddScoped<IDeductionsRepository, DeductionsRepository>();
            services.AddScoped<ISkipPayrollNumberRepository, SkipPayrollNumberRepository>();
            services.AddScoped<ISubcontractorRepository, SubcontractorRepository>();
            services.AddScoped<IPayStubRepository, PayStubRepository>();
            services.AddScoped<IAgencyRepository, AgencyRepository>();
            services.AddScoped<IWorkerRepository, WorkerRepository>();
            services.AddScoped<ICompanyRepository, CompanyRepository>();
            services.AddScoped<IRequestRepository, RequestRepository>();
            services.AddScoped<IRunnerRepository, RunnerRepository>();
            services.AddScoped<ITimesheetRepository, TimesheetRepository>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<IWorkerRequestRepository, WorkerRequestRepository>();
            services.AddScoped<ICandidateRepository, CandidateRepository>();
            services.AddScoped<IShiftRepository, ShiftRepository>();
            services.AddScoped<ICatalogRepository, CatalogRepository>();
            services.AddScoped<ILocationRepository, LocationRepository>();
            services.AddScoped<INotificationDataRepository, NotificationDataRepository>();
            services.AddScoped<INotificationRepository, NotificationRepository>();
            services.AddScoped<IIdentityRepository, IdentityRepository>();
            services.AddScoped<IChatRepository, ChatRepository>();
            return services;
        }

        public IServiceCollection AddServices()
        {
            services.AddSingleton(TimeProvider.System);
            services.AddScoped<IAgencyService, AgencyService>();
            services.AddScoped<IWorkerService, WorkerService>();
            services.AddScoped<IWorkerActivityService, WorkerActivityService>();
            services.AddScoped<IWorkerProfileUpdateService, WorkerProfileUpdateService>();
            services.AddScoped<IWorkerRequirementService, WorkerRequirementService>();
            services.AddScoped<IRequestService, RequestService>();
            services.AddScoped<IRequestDetailsService, RequestDetailsService>();
            services.AddScoped<ISalesService, SalesService>();
            services.AddScoped<IRunnerService, RunnerService>();
            services.AddScoped<IJobSearchService, JobSearchService>();
            services.AddScoped<IRequestApplicantService, RequestApplicantService>();
            services.AddScoped<IRequestInvitationService, RequestInvitationService>();
            services.AddScoped<IRequestApplicantNotificationService, RequestApplicantNotificationService>();
            services.AddScoped<IWeeklyBoardService, WeeklyBoardService>();
            services.AddScoped<INotificationService, NotificationService>();
            services.AddScoped<ICandidateService, CandidateService>();
            services.AddScoped<ICandidateApplicationService, CandidateApplicationService>();
            services.AddScoped<ICompanyService, CompanyService>();
            services.AddScoped<ITimesheetService, TimesheetService>();
            services.AddScoped<IPayStubService, PayStubService>();
            services.AddScoped<IBulkPayStubEmailService, BulkPayStubEmailService>();
            services.AddScoped<IDocumentService, DocumentService>();
            services.AddScoped<IUploadedFilesService, UploadedFilesService>();
            services.AddScoped<IRichTextSanitizer, RichTextSanitizer>();
            services.AddScoped<ISkillService, SkillService>();
            services.AddScoped<ICatalogService, CatalogService>();
            services.AddScoped<IGeocodeService, GeocodeService>();
            services.AddScoped<ICurrentUserService, CurrentUserService>();
            services.AddScoped<IUserAccountService, UserAccountService>();
            services.AddScoped<IUserAdministrationService, UserAdministrationService>();
            services.AddScoped<IAccountNotificationService, AccountNotificationService>();
            services.AddScoped<IUserSessionValidator, UserSessionValidator>();
            services.AddScoped<IPasswordResetService, PasswordResetService>();
            services.AddSingleton<IMicrosoft365AccountService, Microsoft365AccountService>();
            services.AddScoped<IEmailService, EmailService>();
            services.AddScoped<ISendGridService, SendGridService>();
            services.AddScoped<ITeamsService, TeamsService>();
            services.AddScoped<IRazorViewToStringRenderer, RazorViewToStringRenderer>();
            services.AddScoped<IAccountingService, AccountingService>();
            services.AddScoped<ILocationService, LocationService>();
            services.AddScoped<IChatService, ChatService>();
            services.AddScoped<IChatToolDispatcher, ChatToolDispatcher>();
            services.AddScoped<IChatTool, SubmitCompanyLeadTool>();
            services.AddScoped<IChatTool, SearchOpenJobsTool>();
            services.AddScoped<IChatTool, SubmitCandidateTool>();
            services.AddScoped<IChatCompanyRequestService, ChatCompanyRequestService>();
            services.AddScoped<IChatCandidateService, ChatCandidateService>();
            services.AddScoped<IChatResumeService, ChatResumeService>();
            services.AddScoped<IChatRetentionService, ChatRetentionService>();
            services.AddSingleton<IChatModelClient, FoundryChatModelClient>();
            services.AddScoped<CompanyIdFilter>();
            services.AddScoped<AgencyIdFilter>();
            services.AddScoped<CaptchaFilter>();

            // Shared calculation services
            services.AddScoped<ITimesheetCalculatorService, TimesheetCalculatorService>();

            services.AddScoped<IInvoiceService, InvoiceService>();
            services.AddScoped<IInvoiceCountryStrategy, CanadaInvoiceStrategy>();
            services.AddScoped<IInvoiceCountryStrategy, UsaInvoiceStrategy>();
            services.AddScoped<IInvoiceCountryStrategyResolver, InvoiceCountryStrategyResolver>();

            // CRA deduction tables
            services.AddScoped<ICraPdfParser, CraPdfParser>();
            services.AddScoped<IDeductionImportService, DeductionImportService>();
            return services;
        }

        public IServiceCollection AddAdapters()
        {
            services.AddScoped<ICandidateAdapter, CandidateAdapter>();
            services.AddScoped<ICompanyAdapter, CompanyAdapter>();
            services.AddScoped<IWorkerAdapter, WorkerAdapter>();
            services.AddScoped<IRequestAdapter, RequestAdapter>();
            services.AddScoped<IInvoiceDocumentAdapter, InvoiceDocumentAdapter>();
            services.AddScoped<IPayrollDocumentAdapter, PayrollDocumentAdapter>();
            return services;
        }

        public IServiceCollection AddConfigurations(IConfiguration configuration)
        {
            var rates = new Rates();
            configuration.Bind("Rates", rates);
            services.AddSingleton(rates);

            var timeLimits = new TimeLimits();
            configuration.Bind("TimeLimits", timeLimits);
            services.AddSingleton(timeLimits);

            services.Configure<FilesConfiguration>(configuration.GetSection(nameof(FilesConfiguration)));
            services.Configure<List<EmailSettings>>(configuration.GetSection(nameof(EmailSettings)));
            services.Configure<ServiceBusConfiguration>(configuration.GetSection(nameof(ServiceBusConfiguration)));
            services.Configure<TeamsWebhookConfiguration>(configuration.GetSection(nameof(TeamsWebhookConfiguration)));
            services.Configure<GeocodeGoogleConfiguration>(configuration.GetSection(nameof(GeocodeGoogleConfiguration)));
            services.Configure<SendGridConfiguration>(configuration.GetSection(nameof(SendGridConfiguration)));
            services.Configure<Microsoft365Configuration>(configuration.GetSection(nameof(Microsoft365Configuration)));
            services.Configure<MobileAppConfiguration>(configuration.GetSection(nameof(MobileAppConfiguration)));
            services.Configure<PunchConfiguration>(configuration.GetSection(nameof(PunchConfiguration)));
            services.Configure<ChatConfiguration>(configuration.GetSection(nameof(ChatConfiguration)));
            services.Configure<RequestLocalizationOptions>(options =>
            {
                var supportedCultures = new[] { new CultureInfo(EnUsCulture), new CultureInfo(EsCulture) };
                options.DefaultRequestCulture = new RequestCulture(EnUsCulture, EnUsCulture);
                options.SupportedCultures = supportedCultures;
                options.SupportedUICultures = supportedCultures;
                options.RequestCultureProviders.Insert(0, new CustomRequestCultureProvider(async context =>
                    await Task.FromResult(new ProviderCultureResult("en"))));
            });
            services.Configure<ApiBehaviorOptions>(opt =>
            {
                opt.SuppressConsumesConstraintForFormFileParameters = true;
                opt.SuppressInferBindingSourcesForParameters = true;
                opt.SuppressModelStateInvalidFilter = true;
            });
            services.Configure<CookiePolicyOptions>(options =>
            {
                options.CheckConsentNeeded = context => true;
                options.MinimumSameSitePolicy = SameSiteMode.None;
            });
            return services;
        }

        public IServiceCollection AddClients()
        {
            services.AddHttpClient();
            return services;
        }

        public IServiceCollection AddCovenantIdentity(IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString(IdentityConnection) ?? string.Empty;
            services.Configure<IdentityConfiguration>(configuration.GetSection(IdentityConfiguration.SectionName));
            services.AddDbContext<IdentityContext>(options => options
                .UseNpgsql(connectionString)
                .UseOpenIddict()
                .ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning)));
            services.AddOpenIddict().AddCore(options => options.UseEntityFrameworkCore().UseDbContext<IdentityContext>());
            services.AddScoped<OpenIddictSeeder>();
            services.AddMemoryCache();
            services.AddIdentityCore<CovenantUser>(options =>
                {
                    options.Password.RequireDigit = false;
                    options.Password.RequireNonAlphanumeric = false;
                    options.Password.RequiredLength = 6;
                    options.Password.RequireUppercase = false;
                    options.Password.RequireLowercase = false;
                    options.Lockout.AllowedForNewUsers = true;
                    options.Lockout.MaxFailedAccessAttempts = 5;
                    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                })
                .AddRoles<CovenantRole>()
                .AddEntityFrameworkStores<IdentityContext>()
                .AddDefaultTokenProviders()
                .AddSignInManager();
            return services;
        }

        public IServiceCollection AddContainers(WebApplicationBuilder builder)
        {
            var fileConnectionSafe = builder.Configuration.GetConnectionString("FileStorageConnection") ?? string.Empty;

            services.AddSingleton(new AzureStorageConfiguration(
            [
                new AccessKey(InvoicesContainer.ContainerName, fileConnectionSafe),
                new AccessKey(PayStubsContainer.ContainerName, fileConnectionSafe),
                new AccessKey(FilesContainer.ContainerName, fileConnectionSafe),
                new AccessKey(CraTablesContainer.ContainerName, fileConnectionSafe)
            ]));
            services.AddScoped<IInvoicesContainer, InvoicesContainer>();
            services.AddScoped<IPayStubsContainer, PayStubsContainer>();
            services.AddScoped<IFilesContainer, FilesContainer>();
            services.AddScoped<ICraTablesContainer, CraTablesContainer>();
            return services;
        }

        public IServiceCollection AddAzureServiceBusConsumer(WebApplicationBuilder builder)
        {
            var serviceBusConnection = builder.Configuration.GetConnectionString("ServiceBusConnection");

            if (!string.IsNullOrEmpty(serviceBusConnection))
            {
                services.AddSingleton(sp => new SigookBusAdministrationClient(serviceBusConnection));
                services.AddSingleton(sp => new SigookBusClient(serviceBusConnection, sp.GetRequiredService<SigookBusAdministrationClient>(), sp.GetRequiredService<ILogger<SigookBusClient>>()));
                services.AddSingleton<ISigookBusClient>(sp => sp.GetRequiredService<SigookBusClient>());
                services.AddSingleton<IMessagePublisher>(sp => sp.GetRequiredService<SigookBusClient>());
                services.AddSingleton<IAzureServiceBusConsumer, NewCandidateConsumer>();
                services.AddSingleton<IAzureServiceBusConsumer, TeamsConsumer>();
                services.AddSingleton<IAzureServiceBusConsumer, RequestApplicantConsumer>();
                services.AddSingleton<IAzureServiceBusConsumer, BulkPayStubEmailConsumer>();
                services.AddSingleton<IAzureServiceBusConsumer, InvitationConsumer>();
            }

            return services;
        }

        public IServiceCollection AddCovenantHealthChecks(IConfiguration configuration, IWebHostEnvironment environment)
        {
            // Get all connection strings
            var databaseConnection = configuration.GetConnectionString("DefaultConnection");
            var fileStorageConnection = configuration.GetConnectionString("FileStorageConnection");
            var serviceBusConnection = configuration.GetConnectionString("ServiceBusConnection");

            var healthChecksBuilder = services.AddHealthChecks();

            healthChecksBuilder.AddTypeActivatedCheck<DatabaseConfigurationHealthCheck>(
                "config-database",
                HealthStatus.Unhealthy,
                tags: ["config", "ready", "live"],
                args: [databaseConnection!]);

            healthChecksBuilder.AddTypeActivatedCheck<AzureStorageConfigurationHealthCheck>(
                "config-azure-storage",
                HealthStatus.Unhealthy,
                tags: ["config", "ready"],
                args: [fileStorageConnection!]);

            healthChecksBuilder.AddTypeActivatedCheck<ServiceBusConfigurationHealthCheck>(
                "config-service-bus",
                HealthStatus.Unhealthy,
                tags: ["config", "ready"],
                args: [serviceBusConnection!]);

            if (!string.IsNullOrEmpty(databaseConnection))
            {
                healthChecksBuilder.AddDbContextCheck<CovenantContext>(
                    "database-connectivity",
                    HealthStatus.Unhealthy,
                    tags: ["connectivity", "ready", "live"]);
            }

            if (!string.IsNullOrEmpty(configuration.GetConnectionString(IdentityConnection)))
            {
                healthChecksBuilder.AddDbContextCheck<IdentityContext>(
                    "identity-database-connectivity",
                    HealthStatus.Unhealthy,
                    tags: ["connectivity", "ready"]);
            }

            healthChecksBuilder.AddCheck("azure-storage-files-connectivity",
                new AzureStorageHealthCheck(fileStorageConnection, "Files"),
                HealthStatus.Unhealthy,
                tags: ["connectivity", "ready"]);

            healthChecksBuilder.AddCheck("azure-service-bus-connectivity",
                new AzureServiceBusHealthCheck(serviceBusConnection),
                HealthStatus.Unhealthy,
                tags: ["connectivity", "ready"]);

            return services;
        }
    }
}
