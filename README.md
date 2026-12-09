# Pug.Application.Data
![develop - build](https://github.com/NDWX/Pug.Application.Data/workflows/develop%20-%20build/badge.svg?branch=develop) ![main - build and NuGet publish](https://github.com/NDWX/Pug.Application.Data/workflows/master%20-%20build%20and%20NuGet%20publish/badge.svg?branch=master)

[![Lines of Code](https://sonarcloud.io/api/project_badges/measure?project=NDWX_Pug.Application.Data&metric=ncloc)](https://sonarcloud.io/summary/new_code?id=NDWX_Pug.Application.Data) [![Duplicated Lines (%)](https://sonarcloud.io/api/project_badges/measure?project=NDWX_Pug.Application.Data&metric=duplicated_lines_density)](https://sonarcloud.io/summary/new_code?id=NDWX_Pug.Application.Data) [![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=NDWX_Pug.Application.Data&metric=code_smells)](https://sonarcloud.io/summary/new_code?id=NDWX_Pug.Application.Data) [![Technical Debt](https://sonarcloud.io/api/project_badges/measure?project=NDWX_Pug.Application.Data&metric=sqale_index)](https://sonarcloud.io/summary/new_code?id=NDWX_Pug.Application.Data)


[![Maintainability Rating](https://sonarcloud.io/api/project_badges/measure?project=NDWX_Pug.Application.Data&metric=sqale_rating)](https://sonarcloud.io/summary/new_code?id=NDWX_Pug.Application.Data) [![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=NDWX_Pug.Application.Data&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=NDWX_Pug.Application.Data) [![Reliability Rating](https://sonarcloud.io/api/project_badges/measure?project=NDWX_Pug.Application.Data&metric=reliability_rating)](https://sonarcloud.io/summary/new_code?id=NDWX_Pug.Application.Data)

[![Security Rating](https://sonarcloud.io/api/project_badges/measure?project=NDWX_Pug.Application.Data&metric=security_rating)](https://sonarcloud.io/summary/new_code?id=NDWX_Pug.Application.Data) [![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=NDWX_Pug.Application.Data&metric=vulnerabilities)](https://sonarcloud.io/summary/new_code?id=NDWX_Pug.Application.Data)

Pug.Application.Data is a lightweight framework for building relational database access layers in .NET applications. It provides a consistent set of abstractions and base implementations for managing database connections, sessions, and transactions — leaving the choice of database provider and data access library entirely to the implementer.

## Projects Structure

- **Pug.Application.Data.Common**: Core abstractions — `IApplicationData<T>`, `IApplicationDataSession`, `IDataAccessProvider`, `DataExceptionHandler`, and database exception types
- **Pug.Application.Data**: Abstract base implementations — `ApplicationData<T>` and `ApplicationDataSession`
- **Pug.Application.Data.Extensions**: Extension methods on `IApplicationData<T>` for transaction-scoped operations (`Perform`, `PerformAsync`, `Execute`, `ExecuteAsync`)

## Usage

### 1. Define a data session interface

Extend `IApplicationDataSession` with your application's data access operations:

```csharp
using Pug.Application.Data;

public interface IMyDataSession : IApplicationDataSession
{
    Task<MyEntity> GetEntityAsync(string id);
    Task InsertAsync(MyEntity entity);
}
```

### 2. Implement the data session

Extend `ApplicationDataSession` and implement your interface:

```csharp
using System.Data;
using Pug.Application.Data;

public class MyDataSession : ApplicationDataSession, IMyDataSession
{
    public MyDataSession(IDbConnection connection) : base(connection)
    {
    }

    public async Task<MyEntity> GetEntityAsync(string id)
    {
        // use Connection and Transaction properties to execute queries
    }

    public async Task InsertAsync(MyEntity entity)
    {
        // ...
    }
}
```

### 3. Implement the data factory

Extend `ApplicationData<T>` to wire up session creation and schema versioning:

```csharp
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using Pug.Application.Data;

public class MyData : ApplicationData<IMyDataSession>
{
    public MyData(string connectionString, DbProviderFactory providerFactory)
        : base(connectionString, providerFactory)
    {
    }

    protected override IMyDataSession CreateApplicationDataSession(
        IDbConnection connection, DbProviderFactory dataAccessProvider)
    {
        return new MyDataSession(connection);
    }

    protected override IEnumerable<SchemaVersion> InitializeUpgradeScripts()
    {
        return new[]
        {
            new SchemaVersion(1, new[]
            {
                new UpgradeScript("Create entities table", string.Empty,
                    "CREATE TABLE entities (id TEXT PRIMARY KEY, name TEXT NOT NULL);",
                    "DROP TABLE entities;")
            })
        };
    }
}
```

`InitializeUpgradeScripts()` may declare the schema versions in any order, but each version number must be unique: the constructor throws `InvalidOperationException` when a number appears twice. List the scripts of each version in the order they are to run. `GetSchemaUpgradeScripts(currentVersion)` returns the scripts of every version above `currentVersion`, in ascending version order and then in declared order. Each returned `SchemaUpgradeScript` carries its `SchemaVersion` and its `Sequence`, the script's zero-based position within that version. The parameterless `GetSchemaUpgradeScripts()` returns the scripts of every declared version, or an empty list when none are declared.

### 4. Use the data factory

#### Direct session usage

```csharp
IApplicationData<IMyDataSession> data = new MyData(connectionString, providerFactory);

using IMyDataSession session = data.GetSession();
session.BeginTransaction();

try
{
    await session.InsertAsync(entity);
    session.CommitTransaction();
}
catch
{
    session.RollbackTransaction();
    throw;
}
```

#### Transaction-scoped helpers (recommended)

The `Pug.Application.Data.Extensions` package provides helpers that automatically manage session lifetime and `TransactionScope`:

```csharp
using Pug.Application.Data.Extensions;

// Perform an action (no return value)
data.Perform(
    action: (session, ctx) => session.InsertAsync(ctx).GetAwaiter().GetResult(),
    context: entity
);

// Execute a function (with return value)
MyEntity result = data.Execute(
    function: (session, ctx) => session.GetEntityAsync(ctx).GetAwaiter().GetResult(),
    context: entityId
);

// Async variants
await data.PerformAsync(
    action: async (session, ctx) => await session.InsertAsync(ctx),
    context: entity
);

MyEntity result = await data.ExecuteAsync(
    function: async (session, ctx) => await session.GetEntityAsync(ctx),
    context: entityId
);
```

All helpers accept optional `onError`, `errorHandler`, `onSuccess`, and `onFinished` callbacks, and a `TransactionScopeOption` parameter for controlling transaction enlistment behaviour.
