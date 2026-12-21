using InsuranceClaims.Host;
using InsuranceClaims.Host.Bootstrap;

// One-time operator commands run instead of the web application.
if (OperatorCommands.IsCommand(args))
{
    return await OperatorCommands.RunAsync(args, new SystemOperatorConsole());
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddInsuranceClaimsUi();
builder.Services.AddInsuranceClaimsModules(builder.Configuration);

var app = builder.Build();
app.UseInsuranceClaimsApi();

app.MapInsuranceClaimsUi();

app.Run();
return 0;
