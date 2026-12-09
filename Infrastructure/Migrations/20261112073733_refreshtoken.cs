using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations;

/// <inheritdoc />
public partial class Refreshtoken : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Users.Email is narrowed from varchar(500) to varchar(100) before the unique
        // index is created. Normalize the existing values first so the column change
        // cannot silently truncate data or collide on the unique index.
        migrationBuilder.Sql(@"
            UPDATE [Users] SET [Email] = LTRIM(RTRIM([Email]));

            IF EXISTS (SELECT 1 FROM [Users] WHERE LEN([Email]) > 100)
                THROW 50000, 'Users.Email contains values longer than 100 characters. Shorten them before applying this migration.', 1;

            IF EXISTS (SELECT 1 FROM [Users] GROUP BY [Email] HAVING COUNT(*) > 1)
                THROW 50000, 'Users.Email contains duplicate values. Resolve them before applying this migration.', 1;
        ");

        migrationBuilder.AlterColumn<string>(
          name: "Email",
          table: "Users",
          type: "varchar(100)",
          maxLength: 100,
          nullable: false,
          oldClrType: typeof(string),
          oldType: "varchar(500)",
          oldMaxLength: 500);

        // Roles.Code is narrowed from nvarchar(max) to nvarchar(450) before the unique
        // index is created. Normalize the existing values first so the column change
        // cannot silently truncate data or collide on the unique index.
        migrationBuilder.Sql(@"
            UPDATE [Roles] SET [Code] = LTRIM(RTRIM([Code]));

            IF EXISTS (SELECT 1 FROM [Roles] WHERE LEN([Code]) > 450)
                THROW 50000, 'Roles.Code contains values longer than 450 characters. Shorten them before applying this migration.', 1;

            IF EXISTS (SELECT 1 FROM [Roles] GROUP BY [Code] HAVING COUNT(*) > 1)
                THROW 50000, 'Roles.Code contains duplicate values. Resolve them before applying this migration.', 1;
        ");

        migrationBuilder.AlterColumn<string>(
            name: "Code",
            table: "Roles",
            type: "nvarchar(450)",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(max)");

        migrationBuilder.CreateTable(
            name: "RefreshToken",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Token = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                IsRevoked = table.Column<bool>(type: "bit", nullable: false),
                IsUsed = table.Column<bool>(type: "bit", nullable: false),
                RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                CreatedByIp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshToken", x => x.Id);
                table.ForeignKey(
                    name: "FK_RefreshToken_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Users_Email",
            table: "Users",
            column: "Email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Roles_Code",
            table: "Roles",
            column: "Code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshToken_Token",
            table: "RefreshToken",
            column: "Token");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshToken_UserId",
            table: "RefreshToken",
            column: "UserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RefreshToken");

        migrationBuilder.DropIndex(
            name: "IX_Users_Email",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_Roles_Code",
            table: "Roles");

        migrationBuilder.AlterColumn<string>(
            name: "Email",
            table: "Users",
            type: "varchar(500)",
            maxLength: 500,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "varchar(100)",
            oldMaxLength: 100);

        migrationBuilder.AlterColumn<string>(
            name: "Code",
            table: "Roles",
            type: "nvarchar(max)",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(450)");
    }
}
