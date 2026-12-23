using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LupCity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "city_profiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserSub = table.Column<Guid>(type: "uuid", nullable: false),
                    StateJson = table.Column<string>(type: "text", nullable: false),
                    Districts = table.Column<int>(type: "integer", nullable: false),
                    ShowCard = table.Column<bool>(type: "boolean", nullable: false),
                    Ranked = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_city_profiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "city_friendships",
                columns: table => new
                {
                    SenderId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Accepted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_city_friendships", x => new { x.SenderId, x.RecipientId });
                    table.CheckConstraint("ck_city_friendships_distinct", "\"SenderId\" <> \"RecipientId\"");
                    table.ForeignKey(
                        name: "FK_city_friendships_city_profiles_RecipientId",
                        column: x => x.RecipientId,
                        principalTable: "city_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_city_friendships_city_profiles_SenderId",
                        column: x => x.SenderId,
                        principalTable: "city_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "city_gifts",
                columns: table => new
                {
                    SenderId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_city_gifts", x => new { x.SenderId, x.RecipientId, x.Day });
                    table.CheckConstraint("ck_city_gifts_valid", "\"Quantity\" > 0 AND \"SenderId\" <> \"RecipientId\"");
                    table.ForeignKey(
                        name: "FK_city_gifts_city_profiles_RecipientId",
                        column: x => x.RecipientId,
                        principalTable: "city_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_city_gifts_city_profiles_SenderId",
                        column: x => x.SenderId,
                        principalTable: "city_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "city_lots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SellerId = table.Column<Guid>(type: "uuid", nullable: false),
                    BuyerId = table.Column<Guid>(type: "uuid", nullable: true),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Price = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_city_lots", x => x.Id);
                    table.CheckConstraint("ck_city_lots_buyer", "\"BuyerId\" IS NULL OR (\"ClosedAtUtc\" IS NOT NULL AND \"SellerId\" <> \"BuyerId\")");
                    table.CheckConstraint("ck_city_lots_positive", "\"Quantity\" > 0 AND \"Price\" > 0");
                    table.ForeignKey(
                        name: "FK_city_lots_city_profiles_BuyerId",
                        column: x => x.BuyerId,
                        principalTable: "city_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_city_lots_city_profiles_SellerId",
                        column: x => x.SellerId,
                        principalTable: "city_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "city_receipts",
                columns: table => new
                {
                    CityId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_city_receipts", x => new { x.CityId, x.OperationId });
                    table.ForeignKey(
                        name: "FK_city_receipts_city_profiles_CityId",
                        column: x => x.CityId,
                        principalTable: "city_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_city_friendships_RecipientId",
                table: "city_friendships",
                column: "RecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_city_gifts_RecipientId",
                table: "city_gifts",
                column: "RecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_city_lots_BuyerId",
                table: "city_lots",
                column: "BuyerId");

            migrationBuilder.CreateIndex(
                name: "IX_city_lots_ClosedAtUtc_CreatedAtUtc",
                table: "city_lots",
                columns: new[] { "ClosedAtUtc", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_city_lots_SellerId",
                table: "city_lots",
                column: "SellerId");

            migrationBuilder.CreateIndex(
                name: "IX_city_profiles_UserSub",
                table: "city_profiles",
                column: "UserSub",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "city_friendships");

            migrationBuilder.DropTable(
                name: "city_gifts");

            migrationBuilder.DropTable(
                name: "city_lots");

            migrationBuilder.DropTable(
                name: "city_receipts");

            migrationBuilder.DropTable(
                name: "city_profiles");
        }
    }
}
