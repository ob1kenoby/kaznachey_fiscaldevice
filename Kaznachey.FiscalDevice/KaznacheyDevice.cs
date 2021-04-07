using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SkiData.FiscalDevices;
using Atol.Drivers10.Fptr;
using System.Globalization;
using System.Diagnostics;

namespace Kaznachey.FiscalDevice
{
    public class KaznacheyDevice : IFiscalDevice
    {
        #region SDInterfaceProperties
        public string DeviceId
        {
            get { return deviceID; }
            set { deviceID = value; }
        }

        public string Name
        {
            get { return name; }
            set { name = value; }
        }

        public string ShortName => throw new NotImplementedException();

        public FiscalDeviceCapabilities Capabilities
        {
            get { return fiscalDeviceCapabilities; }
        }

        public StateInfo DeviceState
        {
            get { return fiscalPrinter.CheckState(); }
        }
        #endregion

        #region Properties
        private FiscalPrinter fiscalPrinter;
        private Transaction CurrentTransaction;
        private string deviceID;
        private string name;
        private readonly FiscalDeviceCapabilities fiscalDeviceCapabilities;
        #endregion

        #region Events
        public event EventHandler<ErrorOccurredEventArgs> ErrorOccurred;
        public event EventHandler<ErrorClearedEventArgs> ErrorCleared;
        public event EventHandler<IrregularityDetectedEventArgs> IrregularityDetected;
        public event EventHandler<EventArgs> DeviceStateChanged;
        public event EventHandler<JournalizeEventArgs> Journalize;
        public event EventHandler<TraceEventArgs> Trace;
        #endregion

        #region Constructor
        public KaznacheyDevice()
        {
            // Setting the device capabilities
            bool allowVoid = true;          // Allow void of transaction
            bool printNilReceipt = false;   // Print receipts with 0 turnover
            bool printOnlyOnFiscal = true;  // Do not print on a receipt printer (only on fiscal printer)
            this.fiscalDeviceCapabilities = new FiscalDeviceCapabilities(allowVoid, printNilReceipt, printOnlyOnFiscal);
        }
        #endregion

        #region SDInterfaceMethods
        public Result Install(FiscalDeviceConfiguration configuration)
        {
            // ClearError(true);
            this.DeviceId = configuration.DeviceId;
            this.Name = configuration.DeviceName;
            WriteTrace(TraceLevel.Verbose, $"Device ID: {DeviceId}, Device name: {Name}");

            WriteTrace(TraceLevel.Verbose, $"An instance of the FiscalPrinter class is being instantiated (new fiscal device).");
            //The ATOL v10 Library should be @ OEM\FDI folder
            this.fiscalPrinter = new FiscalPrinter(this, configuration.CommunicationChannel.Split(':'));
            // this.errorHandler = new ErrorHandler(this, fiscalPrinter);

            return new Result(fiscalPrinter.FiscalDeviceReady);
        }

        public Result OpenTransaction(TransactionData transactionData)
        {
            if (CurrentTransaction != null)
            {
                if (CurrentTransaction.IsOpen())
                {
                    WriteTrace(TraceLevel.Verbose, $"Another Open Transaction Found. ID {CurrentTransaction.TransactionID}");
                    VoidTransaction();
                }
            }
            CurrentTransaction = new Transaction(this, fiscalPrinter, transactionData.ReferenceId);
            WriteTrace(TraceLevel.Verbose, $"Open Transaction ID {CurrentTransaction.TransactionID}");
            return new Result(CurrentTransaction != null);
        }

        public Result AddDiscount(Discount discount)
        {
            // ATM there is no discount handling
            WriteTrace(TraceLevel.Verbose, discount.ToExtendedString());
            return new Result(true);
        }

        public Result AddItem(Item item)
        {
            bool result = false;
            if (CurrentTransaction.IsOpen())
            {
                CurrentTransaction.AddItem(item);
                result = true;
            }
            return new Result(result);
        }

        public Result AddPayment(Payment payment)
        {
            bool result = false;
            if (CurrentTransaction.IsOpen())
            {
                CurrentTransaction.AddPayment(payment);
                result = true;
            }
            return new Result(result);
        }

        public Result CloseTransaction()
        {
            bool transactionClosed = false;
            if (CurrentTransaction.IsOpen())
            {
                transactionClosed = CurrentTransaction.PrintReceipt();
            }
            else
            {
                WriteTrace(TraceLevel.Error, "There is no open transaction to close.");
            }
            return new Result(transactionClosed);
        }

        public void Dispose()
        {
            WriteTrace(TraceLevel.Verbose, "Disposal of the fiscal driver");
            this.fiscalPrinter.destroy();
        }

        public Result EndOfDay()
        {
            bool shiftClosed = fiscalPrinter.CloseShift();
            return new Result(shiftClosed);
        }

        public void Notify(int notificationId)
        {
            WriteTrace(TraceLevel.Verbose, $"Notification received: {notificationId}");
        }

        /// <summary>
        ///  No Idea that I am doing here, just copypasted it from the old solution and cleaned up  a bit.
        ///  Original one had a comment "Sets the display language."
        /// </summary>
        /// <param name="cultureInfo"></param>
        public void SetDisplayLanguage(CultureInfo cultureInfo)
        {
            WriteTrace(TraceLevel.Verbose, $"SetDisplayLanguage - {cultureInfo.EnglishName}");
            // Set LangIndex = 1???
        }

        public void StartServiceDialog(IntPtr windowHandle, ServiceLevel serviceLevel)
        {
            throw new NotImplementedException();
        }

        public Result VoidTransaction()
        {
            bool transactionClosed = fiscalPrinter.CancelReceipt(CurrentTransaction);
            return new Result(transactionClosed);
        }

        /* Result IFiscalDevice.CloseTransaction()
        {
            WriteTrace(TraceLevel.Error, "Used IFiscalDevice.CloseTransaction()!!!");
            return new Result(CloseTransaction().MethodSuccessful);
        }

        Result IFiscalDevice.VoidTransaction()
        {
            WriteTrace(TraceLevel.Error, "Used IFiscalDevice.VoidTransaction()!!!");
            return VoidTransaction();
        } */
        #endregion

        #region Methods
        public void WriteTrace(TraceLevel traceLevel, string text)
        {
            string traceText = String.Format(CultureInfo.InvariantCulture, "Kaznachey.FiscalDevice: " + text);
            OnTrace(new TraceEventArgs(traceText, traceLevel));
        }

        public void OnErrorOccured(ErrorOccurredEventArgs args)
        {
            WriteTrace(TraceLevel.Error, $"Error Occured: {args.ErrorCode}, {args.ErrorMessage}");
            ErrorOccurred?.Invoke(this, args);
        }

        public void OnErrorCleared(ErrorClearedEventArgs args)
        {
            WriteTrace(TraceLevel.Error, $"Error Cleared: {args.ErrorCode}");
            ErrorCleared?.Invoke(this, args);
        }

        public void OnIrregularityDetected(IrregularityDetectedEventArgs args)
        {
            IrregularityDetected?.Invoke(this, args);
        }

        public void OnDeviceStateChanged(EventArgs args)
        {
            DeviceStateChanged?.Invoke(this, args);
        }

        public void OnJournalize(JournalizeEventArgs args)
        {
            Journalize?.Invoke(this, args);
        }

        public void OnTrace(TraceEventArgs args)
        {
            Trace?.Invoke(this, args);
        }
        #endregion
    }
}
