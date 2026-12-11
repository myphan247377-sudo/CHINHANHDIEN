using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DienChiNhanh.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEncryptedPasswordToAppUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EncryptedPassword",
                table: "AppUsers",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EncryptedPassword",
                table: "AppUsers");
        }
    }
}
