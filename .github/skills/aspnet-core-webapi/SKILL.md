---
name: aspnet-core-webapi
description: Build or change this repository's ASP.NET Core 8 MVC Web API endpoints consistently.
---

# Aligno ASP.NET Core Web API

Use this skill when adding or changing API endpoints, request validation, response contracts, or Swagger documentation in this repository.

## Workflow

1. Check `Aligno.csproj`, `Program.cs`, and neighboring controllers/models. The project targets .NET 8 and uses MVC controllers with Swashbuckle.
2. Keep the existing controller and route conventions. Do not introduce Minimal APIs, persistence, authentication, or packages unless the task requires them.
3. Define clear request and response types when they improve validation or keep internal models out of the public contract.
4. Use `[ApiController]` model validation behavior where applicable. Return deliberate status codes for success, missing resources, invalid requests, and conflicts; don't disguise failures as successful responses.
5. Keep controllers focused on HTTP concerns. Add a service or other abstraction only when it provides a real boundary or reuse.
6. For I/O, use asynchronous calls and propagate `CancellationToken` when the underlying API supports it. Avoid sync-over-async and blanket catches.
7. Update Swagger response metadata for changed endpoint behavior. Add focused tests only where a test project/framework exists or the task establishes one.
8. Run `dotnet build` and report any validation that could not be completed.

For common controller patterns, see [the API cookbook](references/controller-api-cookbook.md).
