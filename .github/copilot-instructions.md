# Aligno Copilot Instructions

- This is an ASP.NET Core Web API targeting `net8.0`, with nullable reference types and implicit usings enabled.
- The API currently uses MVC controllers in `Controllers/`, `[ApiController]`, and Swashbuckle 6.6.2. Follow that approach unless a task explicitly calls for a change.
- Read the existing code and project configuration before proposing a structure or adding dependencies. There is currently no configured database, authentication scheme, or test project; do not assume one.
- Keep changes focused and consistent with nearby code. Do not introduce layers, repositories, frameworks, or packages without a concrete need.
- Use request/response DTOs where they clarify or constrain the public API. Preserve model validation and return appropriate HTTP status codes. Document meaningful response codes for Swagger when changing endpoints.
- Use asynchronous APIs for I/O and pass cancellation tokens through when supported. Avoid sync-over-async and broad exception handling.
- Do not change the target framework, language version, or API style unless requested.
- Validate code changes with `dotnet build`; run `dotnet test` when a test project exists or is added.

Adapted for this repository from [Awesome Copilot's C# instructions](https://github.com/github/awesome-copilot/blob/main/instructions/csharp.instructions.md) and [ASP.NET REST API instructions](https://github.com/github/awesome-copilot/blob/main/instructions/aspnet-rest-apis.instructions.md). Those upstream instructions target newer ASP.NET versions, so repository guidance takes precedence.
