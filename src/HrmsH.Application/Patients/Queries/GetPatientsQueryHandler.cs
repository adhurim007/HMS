using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Models;
using HrmsH.Application.Patients.Dtos;
using HrmsH.Application.Common.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Queries;

public sealed class GetPatientsQueryHandler : IRequestHandler<GetPatientsQuery, PagedResult<PatientDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;

    public GetPatientsQueryHandler(IHrmsDbContext db, ICurrentClinician clinician)
    {
        _db = db;
        _clinician = clinician;
    }

    public async Task<PagedResult<PatientDto>> Handle(GetPatientsQuery request, CancellationToken cancellationToken)
    {
        var p = request.Pagination;

        var query = _db.Patients.AsNoTracking();

        // Doctor-only users see the patients they have seen or are booked to see (a subquery, not an id list in memory).
        if (await _clinician.ScopeAsync(cancellationToken) is { } me)
        {
            var staffId = me.StaffMemberId;
            query = query.Where(x =>
                _db.Visits.Any(v => v.PatientId == x.Id && v.DoctorId == staffId) ||
                _db.Appointments.Any(a => a.PatientId == x.Id && a.DoctorId == staffId));
        }

        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var raw = p.Search.Trim();

            // Some users type "personal number" with spaces/dashes (e.g. 123-45-67).
            // Normalize the term to improve matching against stored values.
            var normalized = raw
                .Replace(" ", string.Empty)
                .Replace("-", string.Empty)
                .Replace("(", string.Empty)
                .Replace(")", string.Empty)
                .Replace(".", string.Empty)
                .Replace("/", string.Empty);

            query = query.Where(x =>
                x.FullName.Contains(raw) ||
                x.MedicalRecordNumber.Contains(raw) ||
                x.MedicalRecordNumber.Contains(normalized) ||
                (x.Phone != null && x.Phone.Contains(raw)) ||
                (x.Phone != null && x.Phone.Contains(normalized)));
        }

        query = (p.SortBy?.ToLowerInvariant()) switch
        {
            "name" => p.SortDesc ? query.OrderByDescending(x => x.FullName) : query.OrderBy(x => x.FullName),
            "mrn" => p.SortDesc ? query.OrderByDescending(x => x.MedicalRecordNumber) : query.OrderBy(x => x.MedicalRecordNumber),
            _ => query.OrderByDescending(x => x.Id)
        };

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .Skip((p.PageNumber - 1) * p.PageSize)
            .Take(p.PageSize)
            .Select(x => new PatientDto
            {
                Id = x.Id,
                MedicalRecordNumber = x.MedicalRecordNumber,
                FullName = x.FullName,
                DateOfBirth = x.DateOfBirth,
                Gender = x.Gender,
                Phone = x.Phone,
                Email = x.Email,
                Address = x.Address,
                BloodGroup = x.BloodGroup,
                ChronicConditions = x.ChronicConditions,
                Allergies = x.Allergies,
                ParentGuardianName = x.ParentGuardianName,
                PediatricMtl = x.PediatricMtl,
                PediatricGjtl = x.PediatricGjtl,
                PediatricPkl = x.PediatricPkl,
                PriorLiveBirth = x.PriorLiveBirth,
                PriorAbortion = x.PriorAbortion
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<PatientDto>
        {
            Items = items,
            TotalCount = total
        };
    }
}

