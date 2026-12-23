using System.Data;

namespace MyServices;

public class InvoiceService : IInvoiceService
{
	private readonly IRepository<Invoice> _invoiceRepository;
	private readonly IRepository<Customer> _customerRepository;
	private readonly IRepository<ProductOrService> _productOrServiceRepository;

	public InvoiceService(IRepository<Invoice> invoiceRepository, IRepository<Customer> customerRepository, IRepository<ProductOrService> productOrServiceRepository)
	{
		_invoiceRepository = invoiceRepository;
		_customerRepository = customerRepository;
		_productOrServiceRepository = productOrServiceRepository;
	}


	public async Task<bool> AnyAsync(int userId, int invoiceNumber, CancellationToken c)
		=> await _invoiceRepository.TableNoTracking.IgnoreQueryFilters().AnyAsync(
					i => i.UserId == userId && i.InvoiceNumber == invoiceNumber, c);
	public async Task<bool> AnyRefrencedToThisAsync(int userId, int invoiceNumber, CancellationToken c)
		=> await _invoiceRepository.TableNoTracking.IgnoreQueryFilters().AnyAsync(
					i => i.UserId == userId && i.PreviousInvoiceNumber == invoiceNumber, c);

	public async Task<Invoice?> GetAsync(int userId, int invoiceNumber, CancellationToken c)
		=> await _invoiceRepository.TableNoTracking.SingleOrDefaultAsync(
					i => i.UserId == userId && i.InvoiceNumber == invoiceNumber, c);

    public async Task<IEnumerable<InvoiceOverviewVM?>> GetAsync(int userId, CancellationToken cancellationToken)
		=> await _invoiceRepository.TableNoTracking.Where(i => i.UserId == userId)
            .Select(i => new InvoiceOverviewVM
            {
                InvoiceNumber = i.InvoiceNumber,
                InvoiceType = i.InvoiceType,
                CustomerFullName = i.CustomerFullName,
                FinalPrice = i.FinalPrice,
                CurrencyType = i.CurrencyType,
                SubmitDate = i.SubmitDate,
                PreviousInvoiceNumber = i.PreviousInvoiceNumber
            }).ToListAsync(cancellationToken);


    public async Task<bool> CreateAsync(InvoiceCreateVM vM, int userId, CancellationToken cancelToken)
	{
		// manage InvoiceNumber (id)

		if (vM.InvoiceNumber <= 0 || await AnyAsync(userId, vM.InvoiceNumber, cancelToken).ConfigureAwait(false))
			vM.InvoiceNumber = GenerateUniqueId(userId);

        // manage customer name
        await CreateCustumerIfNotExists(userId, vM.CustomerFullName, cancelToken).ConfigureAwait(false);


        // create invoice

        ICollection<Row> rows = RowVMsToRows(vM, userId);

		var invoice = new Invoice()
		{
			UserId = userId,
			InvoiceNumber = vM.InvoiceNumber,
			Rows = rows,
			CurrencyType = vM.CurrencyType,
			Debit = vM.Debit,
			Prepayment = vM.Prepayment,
			Description = vM.Description,
			InvoiceType = vM.InvoiceType,
			CustomerFullName = vM.CustomerFullName,
			SubmitDate = vM.WantToSubmit ? DateTime.Now : null,
			PreviousInvoiceNumber = vM.PreviousInvoiceNumber,
			PreviousUserId = vM.PreviousInvoiceNumber == null ? null : userId
		};
		invoice.CalculatePrivateFields();

		await _invoiceRepository.AddAsync(invoice, cancelToken).ConfigureAwait(false);
		return true;
	}

    public async Task UpdateAsync(InvoiceCreateVM vM, int userId, CancellationToken cancellationToken)
	{
		var invoice = await _invoiceRepository.GetByIdAsync(cancellationToken, userId, vM.InvoiceNumber)
						?? throw new NullReferenceException("مورد درخواستی برای بروزرسانی یافت نشد.");

        await CreateCustumerIfNotExists(userId, vM.CustomerFullName, cancellationToken).ConfigureAwait(false);

        ICollection<Row> rows = RowVMsToRows(vM, userId);

		invoice.InvoiceNumber = vM.InvoiceNumber;
		invoice.InvoiceType = vM.InvoiceType;
		invoice.Rows = rows;
		invoice.CurrencyType = vM.CurrencyType;
		invoice.Debit = vM.Debit;
		invoice.Prepayment = vM.Prepayment;
		invoice.Description = vM.Description;
		invoice.CustomerFullName = vM.CustomerFullName;
		invoice.SubmitDate = vM.WantToSubmit ? DateTime.Now : null;
		invoice.CalculatePrivateFields();

		await _invoiceRepository.UpdateAsync(invoice, cancellationToken).ConfigureAwait(false);
	}
	public async Task DeleteAsync(int userId, int invoiceNumber, CancellationToken cancelToken)
	{

		var Invoice = await _invoiceRepository.GetByIdAsync(cancelToken, userId, invoiceNumber)
						?? throw new NullReferenceException("شماره فاکتور موردنظر یافت نشد.");

        if (Invoice.SubmitDate.HasValue)
		{
			if (await AnyRefrencedToThisAsync(userId, invoiceNumber, cancelToken).ConfigureAwait(false))
				throw new InvalidOperationException(
					"یک یا چند فاکتور درحال اشاره به این شماره‌فاکتور هستند. " +
					"برای پاک شدن این فاکتور ابتدا فاکتورهای ارجاع شده را پاک نمایید.");

			Invoice.IsDeleted = true;
			await _invoiceRepository.UpdateAsync(Invoice, cancelToken).ConfigureAwait(false);
		}
		else
		{
			await _invoiceRepository.DeleteAsync(Invoice, cancelToken).ConfigureAwait(false);
		}

	}

    private async Task CreateCustumerIfNotExists(int userId, string? customerFullName, CancellationToken cancelToken)
    {
        if (!customerFullName.HasValue())
            return;

        bool exists = await _customerRepository.TableNoTracking.AnyAsync(
                                c => c.UserId == userId && c.CustomerFullName == customerFullName,
								cancelToken);
        if (exists)
			return;

        await _customerRepository.AddAsync(
            new Customer { UserId = userId, CustomerFullName = customerFullName },
			cancelToken, saveNow: false);
    }

    private ICollection<Row> RowVMsToRows(InvoiceCreateVM vM, int userId)
	{

		ICollection<Row> rows = new List<Row>();
		
		foreach (var rowVM in vM.RowVMs)
		{
			if (rowVM.Title is null)
				continue;

			if (!_productOrServiceRepository.TableNoTracking.Any(p => p.UserId == userId && p.Title == rowVM.Title))
				_productOrServiceRepository.Add(new ProductOrService() { UserId = userId, Title = rowVM.Title }, false);

			var row = new Row()
			{
				Title = rowVM.Title,
				PriceForEach = rowVM.PriceForEach ?? 0,
				Quantity = rowVM.Quantity ?? 1,
				Discount = rowVM.Discount ?? 0,
				TaxPercent = rowVM.TaxPercent ?? 0,
				InvoiceNumber = vM.InvoiceNumber,
				InvoiceUserId = userId
			};
			row.CalculatePrivateFields();
			rows.Add(row);
		}
		if (rows.Count == 0)
			throw new NoNullAllowedException‌("تکمیل حداقل یک ردیف الزامی می‌باشد.");

		return rows;
	}

	public int GenerateUniqueId(int userId)
	{
		var userInvoices = _invoiceRepository.TableNoTracking.IgnoreQueryFilters().Where(i => i.UserId.Equals(userId));
		if (!userInvoices.Any())
			return 1;

		return userInvoices.Max(i => i.InvoiceNumber) + 1;
	}

	public async Task<IEnumerable<string>> GetAllCustomerFullNamesAsync(int userId, CancellationToken cancellationToken)
	{
		var customers = await _customerRepository.TableNoTracking.Where(c => c.UserId.Equals(userId)).Select(c => c.CustomerFullName).ToListAsync(cancellationToken);
		return customers;
	}
	public async Task<IEnumerable<string>> GetAllProductOrServicesAsync(int userId, CancellationToken cancellationToken)
	{
		var products = await _productOrServiceRepository.TableNoTracking.Where(c => c.UserId.Equals(userId)).Select(c => c.Title).ToListAsync(cancellationToken);
		return products;
	}
}
