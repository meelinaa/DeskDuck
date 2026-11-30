using DeskDuck.Cli;
using DeskDuck.Infrastructure.Configuration;

return await DeskDuckCommand.Create(AppPaths.CreateDefault()).Parse(args).InvokeAsync();
