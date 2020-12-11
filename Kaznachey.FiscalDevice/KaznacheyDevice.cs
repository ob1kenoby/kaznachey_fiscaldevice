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
            fiscalPrinter.open();
            if (fiscalPrinter.isOpened())
            {
                // Set param to print Z-report
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_REPORT_TYPE, Constants.LIBFPTR_RT_CLOSE_SHIFT);
                // Print report
                fiscalPrinter.report();
                if (fiscalPrinter.checkDocumentClosed() < 0)
                {
                    WriteTrace(TraceLevel.Error, $"Error while printing Z-report: {fiscalPrinter.errorDescription()}");
                    RaiseError(fiscalPrinter.errorCode(), fiscalPrinter.errorDescription());
                }
            }
            fiscalPrinter.close();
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
            int madeSound = -1;
            if (fiscalPrinter.isOpened())
            {
                // TO DO: Get cashiers name from the settings and set the parameter to fiscal device
                // TO DO: Move the parameter below into the settings
                // Do not print receipts when opening the shift 
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_REPORT_ELECTRONICALLY, true);
                SetCurrentTime();
                madeSound = fiscalPrinter.beep();
            }
            fiscalPrinter.close();
            return new Result(madeSound >= 0);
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
            WriteTrace(TraceLevel.Verbose, $"Setting date and time: {DateTime.Now}");
            fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_DATE_TIME, DateTime.Now);
        }

        private void RaiseError(int errorCode, string errorDescription)
        {
            SkiDataErrorCode sdErrorCode = SkiDataErrorCode.Ok;
            bool fiscalDeviceReady = true;
            switch (errorCode)
            {
                case 1:   // 001 - LIBFPTR_ERROR_CONNECTION_DISABLED - Соединение не установлено
                case 2:   // 002 - LIBFPTR_ERROR_NO_CONNECTION - Нет связи
                case 3:   // 003 - LIBFPTR_ERROR_PORT_BUSY - Порт занят
                case 4:   // 004 - LIBFPTR_ERROR_PORT_NOT_AVAILABLE - Порт недоступен
                    sdErrorCode = SkiDataErrorCode.CommunicationError;
                    fiscalDeviceReady = false;
                    break;
                case 5:   // 005 - LIBFPTR_ERROR_INCORRECT_DATA - Некорректные данные от устройства
                case 6:   // 006 - LIBFPTR_ERROR_INTERNAL - Внутренняя ошибка библиотеки
                case 8:   // 008 - LIBFPTR_ERROR_NO_REQUIRED_PARAM - Не найден обязательный параметр
                case 9:   // 009 - LIBFPTR_ERROR_INVALID_SETTINGS - Некорректные настройки
                case 10:  // 010 - LIBFPTR_ERROR_NOT_CONFIGURED - Драйвер не настроен
                case 14:  // 014 - LIBFPTR_ERROR_NOT_LOADED - Не удалось загрузить библиотеку -- ОСТАНОВИЛСЯ ТУТ
                    sdErrorCode = SkiDataErrorCode.ConfigurationError;
                    fiscalDeviceReady = false;
                    break;
                case 7:   // 007 - LIBFPTR_ERROR_UNSUPPORTED_CAST - Неподдерживаемое преобразование типа параметра
                case 11:  // 011 - LIBFPTR_ERROR_NOT_SUPPORTED - Не поддерживается в данной версии (драйвера или ККТ)
                case 12:  // 012 - LIBFPTR_ERROR_INVALID_MODE - Не поддерживается в данном режиме
                case 13:  // 013 - LIBFPTR_ERROR_INVALID_PARAM - Нeкорректное значение параметра
                    sdErrorCode = SkiDataErrorCode.OtherWarning;
                    fiscalDeviceReady = true;
                    break;
            }
            this.ErrorOccurred?.Invoke(this, new ErrorOccurredEventArgs(errorDescription, sdErrorCode, fiscalDeviceReady);
        }
        #endregion
    }
}
