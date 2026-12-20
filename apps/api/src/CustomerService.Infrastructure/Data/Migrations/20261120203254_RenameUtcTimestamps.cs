using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CustomerService.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenameUtcTimestamps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "CreatedAtUtc",
                table: "Users",
                newName: "Created");

            migrationBuilder.RenameColumn(
                name: "CreatedAtUtc",
                table: "Sessions",
                newName: "Created");

            migrationBuilder.RenameColumn(
                name: "UpdatedAtUtc",
                table: "Customers",
                newName: "Updated");

            migrationBuilder.RenameColumn(
                name: "CreatedAtUtc",
                table: "Customers",
                newName: "Created");

            migrationBuilder.RenameColumn(
                name: "DecidedAtUtc",
                table: "CustomerReviews",
                newName: "Decided");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Created",
                table: "Users",
                newName: "CreatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "Created",
                table: "Sessions",
                newName: "CreatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "Updated",
                table: "Customers",
                newName: "UpdatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "Created",
                table: "Customers",
                newName: "CreatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "Decided",
                table: "CustomerReviews",
                newName: "DecidedAtUtc");
        }
    }
}
