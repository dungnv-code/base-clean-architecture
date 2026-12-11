using Application.DTOs.Common;
using Application.DTOs.EForm;

namespace Basebe.Tests.Common;

public class TResponseTests
{
    [Fact]
    public void SuccessResponse_SetsCodeAndFlags()
    {
        var response = TResponse.SuccessResponse();

        Assert.True(response.Success);
        Assert.Equal(200, response.Code);
    }

    [Fact]
    public void FailResponse_DefaultsTo400()
    {
        var response = TResponse.FailResponse("error");

        Assert.False(response.Success);
        Assert.Equal(400, response.Code);
        Assert.Equal("error", response.Message);
    }

    [Fact]
    public void GenericSuccessResponse_CarriesDataAndMetadata()
    {
        var meta = new MetaDataDTO { Page = 2, PageSize = 20, Total = 42 };

        var response = TResponse<int>.SuccessResponse(7, "ok", meta);

        Assert.True(response.Success);
        Assert.Equal(200, response.Code);
        Assert.Equal(7, response.Data);
        Assert.Same(meta, response.MetaData);
    }

    [Fact]
    public void GenericFailResponse_LeavesDataDefault()
    {
        var response = TResponse<string>.FailResponse("bad", 500);

        Assert.False(response.Success);
        Assert.Equal(500, response.Code);
        Assert.Null(response.Data);
    }
}
