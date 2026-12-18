# ASP.NET Core Controller API Cookbook

These are adaptable patterns, not a required application architecture. Replace placeholder types and services with existing project types; do not add a persistence or validation package just to use an example.

## Retrieve a resource

```csharp
[HttpGet("{id:int}")]
[ProducesResponseType(typeof(ItemResponse), StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
public async Task<ActionResult<ItemResponse>> GetById(
    int id,
    CancellationToken cancellationToken)
{
    var item = await _items.GetByIdAsync(id, cancellationToken);

    return item is null ? NotFound() : Ok(item);
}
```

Use this shape when the project has an asynchronous service boundary. For a synchronous operation, use a synchronous action instead of introducing unnecessary `async`.

## Create a resource

```csharp
public sealed record CreateItemRequest(string Name);

[HttpPost]
[ProducesResponseType(typeof(ItemResponse), StatusCodes.Status201Created)]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
public async Task<ActionResult<ItemResponse>> Create(
    CreateItemRequest request,
    CancellationToken cancellationToken)
{
    var item = await _items.CreateAsync(request, cancellationToken);

    return CreatedAtAction(nameof(GetById), new { id = item.Id }, item);
}
```

Choose `201 Created` with a location when a new resource is created and can be retrieved. Use the actual API contract if it specifies different behavior.

## Validate request data

```csharp
public sealed record CreateItemRequest(
    [property: System.ComponentModel.DataAnnotations.Required]
    [property: System.ComponentModel.DataAnnotations.StringLength(100)]
    string Name);
```

With `[ApiController]`, invalid model state is automatically returned as `400 Bad Request`. Add domain-specific validation where the rule belongs; don't duplicate automatic model-state handling in each action.

## Document response behavior

Use `[ProducesResponseType]` for relevant outcomes so the generated OpenAPI document describes the contract. Keep these annotations aligned with what the action actually returns; avoid listing responses that the endpoint cannot produce.

## Handle errors consistently

Use the existing ASP.NET Core error-handling behavior unless the repository establishes a custom strategy. Return `NotFound()` for absent resources and validation responses for invalid input; do not catch broad exceptions in controllers or return `200 OK` for failures.

## Source

Adapted from [Awesome Copilot's ASP.NET REST API instructions](https://github.com/github/awesome-copilot/blob/main/instructions/aspnet-rest-apis.instructions.md). The upstream cookbook currently covers the Microsoft Copilot SDK, not ASP.NET Web APIs.
