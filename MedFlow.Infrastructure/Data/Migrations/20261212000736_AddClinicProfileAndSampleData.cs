using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddClinicProfileAndSampleData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSample",
                table: "Patients",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "Clinics",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClosingTime",
                table: "Clinics",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Language",
                table: "Clinics",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "es");

            migrationBuilder.AddColumn<string>(
                name: "LogoContentType",
                table: "Clinics",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "LogoData",
                table: "Clinics",
                type: "varbinary(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OnboardingCompletedAt",
                table: "Clinics",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OpeningTime",
                table: "Clinics",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Specialty",
                table: "Clinics",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxId",
                table: "Clinics",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkingDays",
                table: "Clinics",
                type: "nvarchar(max)",
                nullable: true);

            // Clinics that already exist have long been set up: only new clinics see the wizard
            migrationBuilder.Sql("UPDATE Clinics SET OnboardingCompletedAt = SYSUTCDATETIME() WHERE OnboardingCompletedAt IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsSample",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "ClosingTime",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "Language",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "LogoContentType",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "LogoData",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "OnboardingCompletedAt",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "OpeningTime",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "Specialty",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "TaxId",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "WorkingDays",
                table: "Clinics");
        }
    }
}
