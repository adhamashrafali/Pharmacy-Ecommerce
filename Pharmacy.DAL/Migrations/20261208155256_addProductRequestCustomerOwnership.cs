using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pharmacy.DAL.Migrations
{
    /// <inheritdoc />
    public partial class addProductRequestCustomerOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CustomerId",
                table: "ProductRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductRequests_Customer",
                table: "ProductRequests",
                column: "CustomerId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProductRequests_Customers",
                table: "ProductRequests",
                column: "CustomerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProductRequests_Customers",
                table: "ProductRequests");

            migrationBuilder.DropIndex(
                name: "IX_ProductRequests_Customer",
                table: "ProductRequests");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "ProductRequests");
        }
    }
}
