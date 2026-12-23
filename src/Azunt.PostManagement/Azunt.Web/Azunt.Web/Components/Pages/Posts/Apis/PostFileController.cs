using Microsoft.AspNetCore.Mvc;
using Azunt.PostManagement;
using Azunt.Web.Components.Pages.Posts.Services;
using System.Threading.Tasks;
using System.IO;
using System;

namespace Azunt.Apis.Posts
{
    [Route("api/[controller]")]
    [ApiController]
    public class PostFileController : ControllerBase
    {
        private readonly IPostStorageService _storageService;

        public PostFileController(
            [FromKeyedServices(PostStorageRegistration.Default)] IPostStorageService storageService)
        {
            _storageService = storageService;
        }

        /// <summary>
        /// 게시글 첨부파일 다운로드
        /// GET /api/PostFile/{fileName}
        /// </summary>
        [HttpGet("{fileName}")]
        public async Task<IActionResult> Download(string fileName)
        {
            try
            {
                var stream = await _storageService.DownloadAsync(PostFileName.Validate(fileName));
                return File(stream, "application/octet-stream", fileName);
            }
            catch (FileNotFoundException)
            {
                return NotFound($"File not found: {fileName}");
            }
            catch (ArgumentException)
            {
                return BadRequest("Invalid attachment name.");
            }
        }
    }
}
