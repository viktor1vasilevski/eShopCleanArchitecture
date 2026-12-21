using System;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eShopMonolith.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProductSearchEmbeddings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProductSearchEmbeddings",
                columns: table => new
                {
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Vector = table.Column<SqlVector<float>>(type: "vector(1536)", nullable: false),
                    SourceText = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EmbeddedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductSearchEmbeddings", x => x.ProductId);
                    table.ForeignKey(
                        name: "FK_ProductSearchEmbeddings_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProductSearchEmbeddings");
        }
    }
}
