using Krikbuzz.Api.Models;

namespace Krikbuzz.Api.Interfaces;

public interface ITokenService
{
    string CreateToken(User user);
}