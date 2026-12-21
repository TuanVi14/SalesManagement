using System.Text;

namespace SalesManagement.Api.Imports;

/// <summary>Versioned CSV column layouts for the catalog importer.</summary>
public static class ImportTemplates
{
    private static readonly IReadOnlyDictionary<string, string> Templates = new Dictionary<string, string>
    {
        ["units"] = "code,name\r\nCHAI,Chai\r\n",
        ["product-groups"] = "code,name,parentCode\r\nNUOC,Đồ uống,\r\n",
        ["partner-groups"] = "code,name\r\nDL,Đại lý\r\n",
        ["products"] = "code,name,groupCode,type,baseUnitCode,barcode,defaultSalePrice,minStockBase\r\nSP01,Nước mẫu,NUOC,,CHAI,8930000000001,15000,2\r\n",
        ["product-units"] = "productCode,unitCode,factorToBase,barcode\r\nSP01,THUNG,12,8930000000018\r\n",
        ["partners"] = "code,fullName,shortName,phone,address,region,groupCode,isCustomer,isSupplier\r\nDT01,Đối tác thử,Thử,0900000000,Địa chỉ thử,Miền Nam,DL,true,true\r\n",
        ["warehouses"] = "code,name,isDefault\r\nKHO01,Kho thử,false\r\n",
        ["cash-accounts"] = "code,name,method\r\nTM,Tiền mặt,1\r\n"
        ,["opening"] = "kind,productCode,warehouseCode,unitCode,quantityEntered,partnerCode,cashAccountCode,valueVnd,dueDate,sourceRef\r\nStock,SP01,KHO01,CHAI,10,,,400000,,TON01\r\nReceivable,,,,,KH01,,300000,,AR01\r\nPayable,,,,,NCC01,,500000,,AP01\r\nCash,,,,,,TM,1000000,,QUY01\r\n"
    };

    public static bool TryGet(string kind, out byte[] content)
    {
        if (!Templates.TryGetValue(kind, out var template))
        {
            content = [];
            return false;
        }
        var bytes = Encoding.UTF8.GetBytes(template);
        content = [.. Encoding.UTF8.Preamble, .. bytes];
        return true;
    }
}
