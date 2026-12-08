using System.Linq.Expressions;
using Application.DTOs.Common;
using Application.DTOs.EForm;
using Application.DTOs.Role;
using Application.IRepositories;
using Application.IServices;
using Domain.Entities;


namespace Application.Services;

public class RoleService : IRoleService
{
    private readonly IRepository<Role> _repository;
    public RoleService(IRepository<Role> repository)
    {
        _repository = repository;
    }

    public async Task<TResponse<RoleDTOResponse>> GetByIdAsync(Guid id)
    {
        var detailRole = await _repository.GetByIdAsync(id);
        if (detailRole == null)
        {
            return TResponse<RoleDTOResponse>.FailResponse("Không tìm thấy role", 400);
        }
        return TResponse<RoleDTOResponse>.SuccessResponse(new RoleDTOResponse
        {
            Name = detailRole.Name,
            Code = detailRole.Code
        });
    }

    public async Task<TResponse<RoleDTOResponse>> CreateAsync(RoleDTO request)
    {
        if (string.IsNullOrEmpty(request.Name) || string.IsNullOrEmpty(request.Code))
        {
            throw new ArgumentException("Name and Code cannot be null or empty.");
        }

        var role = new Role
        {
            Name = request.Name.Trim(),
            Code = request.Code.Trim()
        };

        var newrole = await _repository.CreateAsync(role);
        return TResponse<RoleDTOResponse>.SuccessResponse(new RoleDTOResponse
        {
            Name = newrole.Name,
            Code = newrole.Code
        });
    }

    public async Task<TResponse<RoleDTOResponse>> UpdateAsync(Guid id, RoleDTO request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Code))
        {
            throw new ArgumentException("Name and Code cannot be null or empty.");
        }

        var existingRole = await _repository.GetByIdAsync(id);
        if (existingRole == null)
        {
            throw new KeyNotFoundException($"Role with ID {id} not found.");
        }

        existingRole.Name = request.Name.Trim();
        existingRole.Code = request.Code.Trim();
        var RoleUpdate = await _repository.UpdateAsync(existingRole);
        return TResponse<RoleDTOResponse>.SuccessResponse(new RoleDTOResponse
        {
            Name = RoleUpdate.Name,
            Code = RoleUpdate.Code
        });
    }

    public async Task<TResponse<List<RoleDTOResponse>>> GetListAsync(RoleQueryDTO query)
    {
        Expression<Func<Role, bool>> predicate = r =>
            (string.IsNullOrWhiteSpace(query.Name) || r.Name.Contains(query.Name)) &&
            (string.IsNullOrWhiteSpace(query.Code) || r.Code.Contains(query.Code));

        var roles = await _repository.GetListAsync(
        predicate: predicate,
        skip: (query.Page - 1) * query.PageSize,
        take: query.PageSize,
         orderBy: "CreatedAt",
        descending: true
        );

        var total = await _repository.CountAsync(predicate);

        var roleDTO = roles.Select(x => new RoleDTOResponse
        {
            Code = x.Code,
            Name = x.Name
        }).ToList();

        return TResponse<List<RoleDTOResponse>>.SuccessResponse(
            roleDTO,
            metaData: new MetaDataDTO { Page = query.Page, PageSize = query.PageSize, Total = total });
    }

    public async Task<TResponse<bool>> DeleteAsync(Guid id)
    {
        var role = await _repository.GetByIdAsync(id);
        if (role == null)
        {
            throw new KeyNotFoundException($"Role with ID {id} not found.");
        }

        await _repository.DeleteAsync(id);
        return TResponse<bool>.SuccessResponse(true);
    }
}
