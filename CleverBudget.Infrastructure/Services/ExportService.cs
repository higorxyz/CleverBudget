using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Interfaces;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Helpers;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CleverBudget.Infrastructure.Services;

/// <summary>Exportações de dados do usuário. CSV em ExportService.Csv.cs e PDF em ExportService.Pdf.cs.</summary>
public partial class ExportService : IExportService
{
    private readonly AppDbContext _context;
    private readonly IBudgetService _budgetService;
    private readonly TimeProvider _timeProvider;

    public ExportService(AppDbContext context, IBudgetService budgetService, TimeProvider timeProvider)
    {
        _context = context;
        _budgetService = budgetService;
        _timeProvider = timeProvider;
    }

}
