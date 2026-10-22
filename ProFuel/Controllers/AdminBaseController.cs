using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ProFuel.Controllers
{
    // Admin screens are always in English, whatever language the visitor chose on the shop
    // (this runs before the form values are read, so numbers are read the English way too)
    [AttributeUsage(AttributeTargets.Class)]
    public class AdminCultureAttribute : Attribute, IResourceFilter
    {
        public void OnResourceExecuting(ResourceExecutingContext context)
        {
            var english = new CultureInfo("en");
            CultureInfo.CurrentCulture = english;
            CultureInfo.CurrentUICulture = english;
        }

        public void OnResourceExecuted(ResourceExecutedContext context) { }
    }

    // Every admin controller inherits from this one: only the Admin role gets in
    [Authorize(Roles = "Admin")]
    [AdminCulture]
    public abstract class AdminBaseController : Controller
    {
    }
}