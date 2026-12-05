using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Journey.Data.Migrations
{
    /// <inheritdoc />
    public partial class AreasAndMaps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AreaId",
                table: "MediaItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "HomeLat",
                table: "Journey",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "HomeLon",
                table: "Journey",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "MainCityLat",
                table: "Journey",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "MainCityLon",
                table: "Journey",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PlaceLat",
                table: "Chapters",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PlaceLon",
                table: "Chapters",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlaceName",
                table: "Chapters",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MapFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    RelativePath = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                    MinLon = table.Column<double>(type: "REAL", nullable: false),
                    MinLat = table.Column<double>(type: "REAL", nullable: false),
                    MaxLon = table.Column<double>(type: "REAL", nullable: false),
                    MaxLat = table.Column<double>(type: "REAL", nullable: false),
                    MinZoom = table.Column<int>(type: "INTEGER", nullable: false),
                    MaxZoom = table.Column<int>(type: "INTEGER", nullable: false),
                    SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                    SourceBuild = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    SchemaVersion = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    DownloadedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MapFiles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MediaItems_AreaId",
                table: "MediaItems",
                column: "AreaId");

            migrationBuilder.CreateIndex(
                name: "IX_MediaItems_LocationSource",
                table: "MediaItems",
                column: "LocationSource");

            migrationBuilder.CreateIndex(
                name: "IX_MapFiles_Kind",
                table: "MapFiles",
                column: "Kind");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MapFiles");

            migrationBuilder.DropIndex(
                name: "IX_MediaItems_AreaId",
                table: "MediaItems");

            migrationBuilder.DropIndex(
                name: "IX_MediaItems_LocationSource",
                table: "MediaItems");

            migrationBuilder.DropColumn(
                name: "AreaId",
                table: "MediaItems");

            migrationBuilder.DropColumn(
                name: "HomeLat",
                table: "Journey");

            migrationBuilder.DropColumn(
                name: "HomeLon",
                table: "Journey");

            migrationBuilder.DropColumn(
                name: "MainCityLat",
                table: "Journey");

            migrationBuilder.DropColumn(
                name: "MainCityLon",
                table: "Journey");

            migrationBuilder.DropColumn(
                name: "PlaceLat",
                table: "Chapters");

            migrationBuilder.DropColumn(
                name: "PlaceLon",
                table: "Chapters");

            migrationBuilder.DropColumn(
                name: "PlaceName",
                table: "Chapters");
        }
    }
}
