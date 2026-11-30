using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoughCut.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AnalysisRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Number = table.Column<int>(type: "INTEGER", nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ThresholdDbfs = table.Column<double>(type: "REAL", nullable: false),
                    MinimumMs = table.Column<long>(type: "INTEGER", nullable: false),
                    HandleMs = table.Column<long>(type: "INTEGER", nullable: false),
                    TranscriptRevision = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnalysisRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AnalysisRuns_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlanDecision",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevisionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CandidateId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Choice = table.Column<string>(type: "TEXT", nullable: false),
                    RemovedStartMs = table.Column<long>(type: "INTEGER", nullable: true),
                    RemovedEndMs = table.Column<long>(type: "INTEGER", nullable: true),
                    FlagsAcknowledged = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanDecision", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanDecision_PlanRevisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "PlanRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Sections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sections_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Candidates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    RunId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    MeasuredStartMs = table.Column<long>(type: "INTEGER", nullable: true),
                    MeasuredEndMs = table.Column<long>(type: "INTEGER", nullable: true),
                    ProposedStartMs = table.Column<long>(type: "INTEGER", nullable: true),
                    ProposedEndMs = table.Column<long>(type: "INTEGER", nullable: true),
                    EarlierTakeId = table.Column<Guid>(type: "TEXT", nullable: true),
                    LaterTakeId = table.Column<Guid>(type: "TEXT", nullable: true),
                    EarlierStartMs = table.Column<long>(type: "INTEGER", nullable: true),
                    EarlierEndMs = table.Column<long>(type: "INTEGER", nullable: true),
                    LaterStartMs = table.Column<long>(type: "INTEGER", nullable: true),
                    LaterEndMs = table.Column<long>(type: "INTEGER", nullable: true),
                    Similarity = table.Column<double>(type: "REAL", nullable: true),
                    EarlierText = table.Column<string>(type: "TEXT", nullable: true),
                    LaterText = table.Column<string>(type: "TEXT", nullable: true),
                    Flags = table.Column<string>(type: "TEXT", nullable: false),
                    Superseded = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Candidates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Candidates_AnalysisRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "AnalysisRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ConfirmedTake",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Index = table.Column<int>(type: "INTEGER", nullable: false),
                    StartMs = table.Column<long>(type: "INTEGER", nullable: false),
                    EndMs = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfirmedTake", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConfirmedTake_Sections_SectionId",
                        column: x => x.SectionId,
                        principalTable: "Sections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisRuns_ProjectId_Number",
                table: "AnalysisRuns",
                columns: new[] { "ProjectId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_ProjectId_Superseded",
                table: "Candidates",
                columns: new[] { "ProjectId", "Superseded" });

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_RunId",
                table: "Candidates",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_ConfirmedTake_SectionId",
                table: "ConfirmedTake",
                column: "SectionId");

            migrationBuilder.CreateIndex(
                name: "IX_PlanDecision_RevisionId_CandidateId",
                table: "PlanDecision",
                columns: new[] { "RevisionId", "CandidateId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sections_ProjectId",
                table: "Sections",
                column: "ProjectId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Candidates");

            migrationBuilder.DropTable(
                name: "ConfirmedTake");

            migrationBuilder.DropTable(
                name: "PlanDecision");

            migrationBuilder.DropTable(
                name: "AnalysisRuns");

            migrationBuilder.DropTable(
                name: "Sections");
        }
    }
}
