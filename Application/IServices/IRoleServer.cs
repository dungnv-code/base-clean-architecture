using Application.DTOs.EForm;
using Application.DTOs.Role;
namespace Application.IServices;

public interface IRoleService
{
    Task<TResponse<RoleDTOResponse>> GetByIdAsync(Guid id);
    Task<TResponse<RoleDTOResponse>> CreateAsync(RoleDTO request);
    Task<TResponse<RoleDTOResponse>> UpdateAsync(Guid id, RoleDTO request);
    Task<TResponse<List<RoleDTOResponse>>> GetListAsync(RoleQueryDTO query);
    Task<TResponse<bool>> DeleteAsync(Guid id);
}
