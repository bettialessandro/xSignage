using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace XSignage.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class WebPageAndRotation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Rotation",
                table: "Screens",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Url",
                table: "MediaAssets",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Rotation",
                table: "Screens");

            migrationBuilder.DropColumn(
                name: "Url",
                table: "MediaAssets");
        }
    }
}
