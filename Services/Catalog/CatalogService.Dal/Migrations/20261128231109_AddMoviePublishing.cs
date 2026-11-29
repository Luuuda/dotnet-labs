using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CatalogService.Dal.Migrations
{
    /// <inheritdoc />
    public partial class AddMoviePublishing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPublished",
                table: "Movies",
                type: "bit",
                nullable: false,
                defaultValue: true);                 // уже наявні фільми лишаються опублікованими

            migrationBuilder.AddColumn<DateTime>(
                name: "PublishedAt",
                table: "Movies",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsPublished",
                table: "Movies");

            migrationBuilder.DropColumn(
                name: "PublishedAt",
                table: "Movies");
        }
    }
}
