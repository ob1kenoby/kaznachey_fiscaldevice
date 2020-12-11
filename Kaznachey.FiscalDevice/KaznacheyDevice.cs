using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
using SkiData.FiscalDevices;
using Atol.Drivers10.Fptr;
using System.Globalization;

namespace Kaznachey.FiscalDevice
{
    public class KaznacheyDevice : IFiscalDevice2
    {
        #region SDInterfaceProperties
        public string DeviceId => throw new NotImplementedException();

        public string Name => throw new NotImplementedException();

        public string ShortName => throw new NotImplementedException();

        public FiscalDeviceCapabilities Capabilities => throw new NotImplementedException();

        public StateInfo DeviceState => throw new NotImplementedException();
        #endregion

        #region Properties
        private readonly IFptr fiscalPrinter;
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
            //@"C:\Users\mise\Documents\FDI\FDITest\fptr10.dll"
            this.fiscalPrinter = new Fptr();

            // Sets model of the printer to Kaznachey
            string fiscalModel = Constants.LIBFPTR_MODEL_KAZNACHEY_FA.ToString();
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_MODEL, fiscalModel);

            // Connection via Ethernet
            string connection = Constants.LIBFPTR_PORT_TCPIP.ToString();
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_PORT, connection);
            WriteTrace(TraceLevel.Verbose, $"Installing Fiscal Device {fiscalModel} via {connection}.");
        }
        #endregion

        #region SDInterfaceMethods
        public Result AddDiscount(Discount discount)
        {
            throw new NotImplementedException();
        }

        public Result AddItem(Item item)
        {
            throw new NotImplementedException();
        }

        public Result AddPayment(Payment payment)
        {
            throw new NotImplementedException();
        }

        public TransactionResult CloseTransaction()
        {
            throw new NotImplementedException();
        }

        public void Dispose()
        {
            this.fiscalPrinter.destroy();
        }

        public Result EndOfDay()
        {
            throw new NotImplementedException();
        }

        public Result Install(FiscalDeviceConfiguration configuration)
        {
            // Sets IP address and port of fiscal device
            // Sets MAC to fiscal device
            string[] IPSettings = configuration.CommunicationChannel.Split(':');
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS, IPSettings[0]);
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPPORT, IPSettings[1]);
            fiscalPrinter.applySingleSettings();
            WriteTrace(TraceLevel.Verbose, $"Connection Settings: {fiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS)}:" +
                $"{fiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPPORT)}");

            // Test the connection
            fiscalPrinter.open();
            bool isOpened = fiscalPrinter.isOpened();
            if (isOpened)
            {
                SetCurrentTime();
                fiscalPrinter.beep();
            }
            fiscalPrinter.close();
            return new Result(isOpened);
        }

        public void Notify(int notificationId)
        {
            throw new NotImplementedException();
        }

        public Result OpenTransaction(TransactionData transactionData)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        ///  No Idea that I am doing here, just copypasted it from the old solution and cleaned up  a bit.
        ///  Original one had a comment "Sets the display language."
        /// </summary>
        /// <param name="cultureInfo"></param>
        public void SetDisplayLanguage(CultureInfo cultureInfo)
        {
            // this.WriteTrace(TraceLevel.Verbose, $"SetDisplayLanguage - {cultureInfo.EnglishName}");
            // Set LangIndex = 1???
        }

        public void StartServiceDialog(IntPtr windowHandle, ServiceLevel serviceLevel)
        {
            throw new NotImplementedException();
        }

        public Result VoidTransaction()
        {
            throw new NotImplementedException();
        }

        Result IFiscalDevice.CloseTransaction()
        {
            throw new NotImplementedException();
        }
        #endregion

        #region Methods
        private void WriteTrace(TraceLevel traceLevel, string text)
        {
            string traceText = String.Format(CultureInfo.InvariantCulture, "Kaznachey.FiscalDevice: " + text);
            Trace?.Invoke(this, new TraceEventArgs(traceText, traceLevel));
        }

        private void SetCurrentTime()
        {
            fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_DATE_TIME, DateTime.Now);
        }
        #endregion
    }
}
