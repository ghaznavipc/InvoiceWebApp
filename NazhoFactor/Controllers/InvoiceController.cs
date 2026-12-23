namespace NazhoFactor.Controllers;

[Authorize]
public class InvoiceController(IInvoiceService invoiceService) : Controller
{
	private readonly IInvoiceService _invoiceService = invoiceService;


    // GET: Invoice
    [HttpGet("[controller]")]
	public async Task<ActionResult> List(CancellationToken cancelToken)
	{
		var userId = User.Identity!.GetUserId().ToInt();
		var overviewVMs = await _invoiceService.GetAsync(userId, cancelToken);

		return View(overviewVMs);
	}

    // GET: Invoice/5
    [HttpGet("[controller]/{id:int:required}")]
	public async Task<ActionResult> Index(int id, CancellationToken cancelToken)
	{
		var userId = User.Identity!.GetUserId().ToInt();

		var invoice = await _invoiceService.GetAsync(userId: userId, invoiceNumber: id, cancelToken);
		if (invoice is null) return NotFound();

		var invoiceVM = invoice.ToInvoiceDetailsVM();
		return View(invoiceVM);
	}

	[HttpGet]
	public async Task<ActionResult> Create(int id, CancellationToken cancelToken)
	{
		var userId = User.Identity!.GetUserId().ToInt();

		var vM = new InvoiceCreateVM() { RowVMs = null! };

		if (id > 0)
		{
			var invoice = await _invoiceService.GetAsync(userId: userId, invoiceNumber: id, cancelToken);
			if (invoice is null)
				return NotFound();

			vM = invoice.ToInvoiceCreateVM();
			vM.PreviousInvoiceNumber = id;
		}

		vM.InvoiceNumber = _invoiceService.GenerateUniqueId(userId);
		vM.CustomerFullNames = await _invoiceService.GetAllCustomerFullNamesAsync(userId, cancelToken);
		vM.ProductOrServiceTitles = await _invoiceService.GetAllProductOrServicesAsync(userId, cancelToken);

		return View(vM);
	}

	[HttpPost]
	[ValidateAntiForgeryToken]
	public async Task<ActionResult> CreateAsync(InvoiceCreateVM vM, CancellationToken cancelToken)
	{
		if (!ModelState.IsValid)
			return View();

		var userId = User.Identity!.GetUserId().ToInt();

		await _invoiceService.CreateAsync(vM, userId, cancelToken);
		return RedirectToAction(nameof(List));
	}


	[HttpGet]
	public async Task<ActionResult> Update(int id, CancellationToken cancelToken)
    {

        int userId = User.Identity!.GetUserId().ToInt();
        var invoice = await _invoiceService.GetAsync(userId: userId, invoiceNumber: id, cancelToken);
        if (invoice is null)
            return NotFound();

        if (invoice.SubmitDate.HasValue)
        {
            if (await _invoiceService.AnyRefrencedToThisAsync(userId, invoiceNumber: id, cancelToken))
            {
                TempData["Type"] = "danger";
                TempData["Message"] = "نمی‌توان چند فاکتور را به یکی عطف داد. در حال حاضر فاکتور دیگری به این فاکتور عطف دارد.";

                return RedirectToAction(nameof(List));
            }

            // create new with reference to previous
            return RedirectToAction(nameof(Create), new { id });
        }

        InvoiceCreateVM vM = invoice.ToInvoiceCreateVM();
        vM.CustomerFullNames = await _invoiceService.GetAllCustomerFullNamesAsync(userId, cancelToken);
        vM.ProductOrServiceTitles = await _invoiceService.GetAllProductOrServicesAsync(userId, cancelToken);

        return View(vM);
    }

    [HttpPost]
	[ValidateAntiForgeryToken]
	public async Task<ActionResult> UpdateAsync(InvoiceCreateVM vM, CancellationToken cancelToken)
	{
		if (!ModelState.IsValid)
			return View();

        int userId = User.Identity!.GetUserId().ToInt();
		await _invoiceService.UpdateAsync(vM, userId, cancelToken);

		return RedirectToAction(nameof(Index), vM.InvoiceNumber);
	}



	[HttpGet]
	public async Task<ActionResult> Delete(int id, CancellationToken cancelToken)
	{
		var userId = User.Identity!.GetUserId().ToInt();
		var invoice = await _invoiceService.GetAsync(userId: userId, invoiceNumber: id, cancelToken);

		if (invoice is null)
			return NotFound();

		var invoiceDeleteVM = new InvoiceDeleteVM()
		{
			InvoiceNumber = invoice.InvoiceNumber,
			InvoiceType = invoice.InvoiceType,
			FinalPrice = invoice.FinalPrice,
			CurrencyType = invoice.CurrencyType,
		};

		return View(invoiceDeleteVM);
	}

	[HttpPost]
	[ValidateAntiForgeryToken]
	public async Task<ActionResult> DeleteAsync(InvoiceDeleteVM vM, CancellationToken cancelToken)
	{
		if (!ModelState.IsValid)
			return View(vM);

		var userId = User.Identity!.GetUserId().ToInt();

		try
		{
			await _invoiceService.DeleteAsync(userId, vM.InvoiceNumber, cancelToken);
			return RedirectToAction(nameof(List));
		}
        catch (NullReferenceException e)
		{
			ModelState.AddModelError("", e.Message);
		}
        catch (InvalidOperationException e)
		{
			ModelState.AddModelError("", e.Message);
		}
		catch (Exception)
		{
			ModelState.AddModelError("", "خطای غیرمنتظره‌ای در هنگام حذف کردن رخ داد.");
        }

		return View(vM);
	}
}
