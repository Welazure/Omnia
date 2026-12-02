using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore;
using Omnia.Api.Data;

namespace Omnia.Api.Tests;

public class OmniaDbContextModelTests
{
    [Fact]
    public void OmniaDbContext_Model_UserColumnsMatchArchitecture()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var user = model.FindEntityType(typeof(User))!;

        Assert.Equal("Users", user.GetTableName());
        Assert.Equal(
            new[] { "CreatedAt", "Email", "Id", "PasswordHash", "TokenVersion" },
            user.GetProperties().Select(property => property.Name).OrderBy(name => name).ToArray());

        Assert.Equal("Id", user.FindPrimaryKey()!.Properties.Single().Name);

        var emailIndex = user.GetIndexes().Single();
        Assert.True(emailIndex.IsUnique);
        Assert.Equal("Email", emailIndex.Properties.Single().Name);
    }

    [Fact]
    public void OmniaDbContext_Model_ClipColumnsMatchArchitecture()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var clip = model.FindEntityType(typeof(Clip))!;

        Assert.Equal("Clips", clip.GetTableName());
        Assert.Equal(
            new[] { "Content", "CreatedAt", "DeviceId", "Id", "Sequence", "UserId" },
            clip.GetProperties().Select(property => property.Name).OrderBy(name => name).ToArray());

        Assert.Equal("Id", clip.FindPrimaryKey()!.Properties.Single().Name);
        Assert.True(clip.FindProperty("DeviceId")!.IsNullable);
        Assert.True(clip.FindProperty("Sequence")!.ValueGenerated.HasFlag(ValueGenerated.OnAdd));

        var foreignKey = clip.GetForeignKeys().Single();
        Assert.Equal("UserId", foreignKey.Properties.Single().Name);
        Assert.Equal("Users", foreignKey.PrincipalEntityType.GetTableName());

        var listIndex = clip.GetIndexes().Single();
        Assert.Equal(new[] { "UserId", "Sequence" }, listIndex.Properties.Select(property => property.Name));
        Assert.False(listIndex.IsUnique);
        Assert.True(listIndex.IsDescending![1]);
    }

    [Fact]
    public void OmniaDbContext_Model_RefreshTokenColumnsMatchArchitecture()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var token = model.FindEntityType(typeof(RefreshToken))!;

        Assert.Equal("RefreshTokens", token.GetTableName());
        Assert.Equal(
            new[] { "CreatedAt", "DeviceId", "ExpiresAt", "Id", "RevokedAt", "TokenHash", "UserId" },
            token.GetProperties().Select(property => property.Name).OrderBy(name => name).ToArray());

        Assert.Contains(token.GetIndexes(), index => index.IsUnique &&
            index.Properties.Single().Name == nameof(RefreshToken.TokenHash));
        Assert.Contains(token.GetIndexes(), index => !index.IsUnique &&
            index.Properties.Single().Name == nameof(RefreshToken.UserId));
    }

    private static OmniaDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<OmniaDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=omnia_model;Username=omnia;Password=omnia")
            .Options;

        return new OmniaDbContext(options);
    }
}
