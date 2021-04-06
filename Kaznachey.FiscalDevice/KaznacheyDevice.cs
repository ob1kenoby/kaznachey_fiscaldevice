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
    public class KaznacheyDevice : IFiscalDevice2
    {
        #region SDInterfaceProperties
        public string DeviceId
        {
            get { return _deviceID; }
            set { _deviceID = value; }
        }

        public string Name
        {
            get { return _name; }
            set { _name = value; }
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
        private ErrorHandler errorHandler;
        private string _deviceID;
        private string _name;
        private readonly FiscalDeviceCapabilities fiscalDeviceCapabilities;
        private bool hasWarning = false;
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
            ClearError(true);

            WriteTrace(TraceLevel.Verbose, $"An instance of the Fptr class is being instantiated (new fiscal device).");
            //The ATOL v10 Library should be @ OEM\FDI folder
            this.fiscalPrinter = new FiscalPrinter(this);
            this.errorHandler = new ErrorHandler(this, fiscalPrinter);

            WriteTrace(TraceLevel.Verbose, $"Setting the model of the fiscal printer.");
            // Sets model of the printer to Kaznachey
            // TO DO: Make config file with the ability to select any ATOL printer
            string fiscalModel = Constants.LIBFPTR_MODEL_KAZNACHEY_FA.ToString();
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_MODEL, fiscalModel);
            WriteTrace(TraceLevel.Verbose, $"The model of the fiscal printer is set to {fiscalModel}.");

            // Connection via Ethernet
            // TO DO Get type of connection from FiscalDeviceConfiguration
            string connection = Constants.LIBFPTR_PORT_TCPIP.ToString();
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_PORT, connection);
            WriteTrace(TraceLevel.Verbose, $"Installing Fiscal Device {fiscalModel} via {connection}.");

            this.DeviceId = configuration.DeviceId;
            this.Name = configuration.DeviceName;
            WriteTrace(TraceLevel.Verbose, $"Device ID: {DeviceId}, Device name: {Name}");

            // Sets IP address and port of fiscal device
            // If adding serial connection - move to separate method
            string[] IPSettings = configuration.CommunicationChannel.Split(':');
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS, IPSettings[0]);
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPPORT, IPSettings[1]);
            fiscalPrinter.applySingleSettings();
            WriteTrace(TraceLevel.Verbose, $"Connection Settings: {fiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS)}:" +
                $"{fiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPPORT)}");

            // Test the connection
            bool result = false;
            if (fiscalPrinter.OpenConnection())
            {
                // Set the Cashier.
                // TODO: Get cashiers name from the settings and set the parameter to fiscal device
                // Enable it only if it's a desktop printer
                // FiscalPrinter.setParam(1021, "Иванов Иван");
                // FiscalPrinter.setParam(1203, "123456789047");
                // Do not print receipts when opening the shift.
                // TO DO: Get that from the settings file.
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_REPORT_ELECTRONICALLY, true);
                fiscalPrinter.SetCurrentTime();
                result = fiscalPrinter.ResultToBool(fiscalPrinter.beep());
            }
            fiscalPrinter.CloseConnection();
            WriteTrace(TraceLevel.Verbose, $"Initialisation succesfull: {result}");

            if (!result)
            {
                CheckError();
            }
            return new Result(result);
        }

        public Result OpenTransaction(TransactionData transactionData)
        {
            if (CurrentTransaction != null && CurrentTransaction.IsOpen())
            {
                WriteTrace(TraceLevel.Verbose, $"Another Open Transaction Found. ID {CurrentTransaction.TransactionID}");
                VoidTransaction();
            }
            WriteTrace(TraceLevel.Verbose, $"Open Transaction ID {CurrentTransaction.TransactionID}");
            CurrentTransaction = new Transaction(this, fiscalPrinter, transactionData.ReferenceId);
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

        public TransactionResult CloseTransaction()
        {
            bool transactionClosed = false;
            if (CurrentTransaction.IsOpen() && fiscalPrinter.OpenConnection())
            {
                int attemptCount = 0;
                while (!transactionClosed && attemptCount < 3)
                {
                    attemptCount++;
                    transactionClosed = fiscalPrinter.ResultToBool(fiscalPrinter.closeReceipt());
                    WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, transaction closed: {transactionClosed}");
                }
                if (transactionClosed && !fiscalPrinter.ResultToBool(fiscalPrinter.checkDocumentClosed()))
                {
                    CurrentTransaction.Close();
                }
                else
                {
                    CheckError();
                }
            }
            else
            {
                WriteTrace(TraceLevel.Error, "There is no open transaction to close.");
            }
            fiscalPrinter.CloseConnection();
            return new TransactionResult(transactionClosed, CurrentTransaction.TransactionID, "", new ReceiptElement[0]);
        }

        public void Dispose()
        {
            WriteTrace(TraceLevel.Verbose, "Disposal of the fiscal driver");
            this.fiscalPrinter.destroy();
        }

        public Result EndOfDay()
        {
            bool shiftClosed = false;
            if (fiscalPrinter.OpenConnection())
            {
                shiftClosed = fiscalPrinter.getParamInt(Constants.LIBFPTR_PARAM_SHIFT_STATE) == Constants.LIBFPTR_SS_CLOSED;
                WriteTrace(TraceLevel.Verbose, $"Shift is not opened: {shiftClosed}");
                if (!shiftClosed)
                    {
                    // Set param to print Z-report
                    fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_REPORT_TYPE, Constants.LIBFPTR_RT_CLOSE_SHIFT);
                    // Print report
                    int attemptCount = 0;
                    while (!shiftClosed && attemptCount < 3)
                    {
                        attemptCount++;
                        shiftClosed = fiscalPrinter.ResultToBool(fiscalPrinter.report());
                        WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, shift closed: {shiftClosed}");
                        if (!shiftClosed && fiscalPrinter.errorCode() == 69)
                        {
                            this.VoidTransaction();
                        }
                    }
                    if (!shiftClosed || !fiscalPrinter.ResultToBool(fiscalPrinter.checkDocumentClosed()))
                    {
                        WriteTrace(TraceLevel.Error, $"Error while printing Z-report (shift not closed): {fiscalPrinter.errorDescription()}");
                        CheckError();
                    }
                }
            }
            else
            {
                CheckError();
            }
            fiscalPrinter.CloseConnection();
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
            if (fiscalPrinter.OpenConnection() && CurrentTransaction.IsOpen())
            {
                if (fiscalPrinter.ResultToBool(fiscalPrinter.cancelReceipt()))
                {
                    CurrentTransaction.Close();
                }
                else
                {
                    CheckError();
                }
            }
            return new Result(!CurrentTransaction.IsOpen());
        }

        Result IFiscalDevice.CloseTransaction()
        {
            WriteTrace(TraceLevel.Error, "Used IFiscalDevice.CloseTransaction()!!!");
            return new Result(CloseTransaction().MethodSuccessful);
        }

        Result IFiscalDevice.VoidTransaction()
        {
            WriteTrace(TraceLevel.Error, "Used IFiscalDevice.VoidTransaction()!!!");
            return VoidTransaction();
        }
        #endregion

        #region Methods
        public void WriteTrace(TraceLevel traceLevel, string text)
        {
            string traceText = String.Format(CultureInfo.InvariantCulture, "Kaznachey.FiscalDevice: " + text);
            OnTrace(new TraceEventArgs(traceText, traceLevel));
        }

        public void OnErrorOccured(ErrorOccurredEventArgs args)
        {
            ErrorOccurred?.Invoke(this, args);
        }

        public void OnErrorCleared(ErrorClearedEventArgs args)
        {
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

        public void ClearError(bool fiscalDeviceReady)
        {
            //this.ErrorCleared?.Invoke(this, new ErrorClearedEventArgs(SkiDataErrorCode.Ok, fiscalDeviceReady));
            //this.IrregularityDetected?.Invoke(this, new IrregularityDetectedEventArgs("Ok", SkiDataIrregularityCode.Ok));
            //if (deviceStateReady != fiscalDeviceReady)
            //{
            //    this.DeviceStateChanged?.Invoke(this, new EventArgs());
            //    deviceStateReady = fiscalDeviceReady;
            //}
        }

        public StateInfo CheckError()
        {
            int errorCode = fiscalPrinter.errorCode();
            string errorDescription = fiscalPrinter.errorDescription();
            WriteTrace(TraceLevel.Error, $"Fiscal device error: {errorCode}: {errorDescription}");
            SkiDataErrorCode sdErrorCode = SkiDataErrorCode.Ok;
            bool fiscalDeviceReady = true;
            switch (errorCode)
            {
                // Errors communicating with the device
                case 1:     // 001 - LIBFPTR_ERROR_CONNECTION_DISABLED - Соединение не установлено
                case 2:     // 002 - LIBFPTR_ERROR_NO_CONNECTION - Нет связи
                case 3:     // 003 - LIBFPTR_ERROR_PORT_BUSY - Порт занят
                case 4:     // 004 - LIBFPTR_ERROR_PORT_NOT_AVAILABLE - Порт недоступен
                    sdErrorCode = SkiDataErrorCode.CommunicationError;
                    fiscalDeviceReady = false;
                    break;
                // Internal errors that prevents device from working
                case 5:     // 005 - LIBFPTR_ERROR_INCORRECT_DATA - Некорректные данные от устройства
                case 6:     // 006 - LIBFPTR_ERROR_INTERNAL - Внутренняя ошибка библиотеки
                case 8:     // 008 - LIBFPTR_ERROR_NO_REQUIRED_PARAM - Не найден обязательный параметр
                case 9:     // 009 - LIBFPTR_ERROR_INVALID_SETTINGS - Некорректные настройки
                case 10:    // 010 - LIBFPTR_ERROR_NOT_CONFIGURED - Драйвер не настроен
                case 14:    // 014 - LIBFPTR_ERROR_NOT_LOADED - Не удалось загрузить библиотеку 
                    sdErrorCode = SkiDataErrorCode.ConfigurationError;
                    fiscalDeviceReady = false;
                    break;
                case 44:    // 044 - LIBFPTR_ERROR_NO_PAPER - Нет бумаги
                    sdErrorCode = SkiDataErrorCode.OutOfPaper;
                    fiscalDeviceReady = false;
                    break;
                case 45:    // 045 - LIBFPTR_ERROR_COVER_OPENED - Открыта крышка
                case 46:    // 046 - LIBFPTR_ERROR_PRINTER_FAULT - Нет связи с принтером чеков
                case 47:    // 047 - LIBFPTR_ERROR_MECHANICAL_FAULT - Механическая ошибка печатающего устройства
                    sdErrorCode = SkiDataErrorCode.DeviceError;
                    fiscalDeviceReady = false;
                    break;
                // Some other errors that I don't yet know how to handle or that does not prevent the device from working
                case 7:     // 007 - LIBFPTR_ERROR_UNSUPPORTED_CAST - Неподдерживаемое преобразование типа параметра
                case 11:    // 011 - LIBFPTR_ERROR_NOT_SUPPORTED - Не поддерживается в данной версии (драйвера или ККТ)
                case 12:    // 012 - LIBFPTR_ERROR_INVALID_MODE - Не поддерживается в данном режиме
                case 13:    // 013 - LIBFPTR_ERROR_INVALID_PARAM - Нeкорректное значение параметра
                case 15:    // 015 - LIBFPTR_ERROR_UNKNOWN - Неизвестная ошибка -- STOPED HERE
                case 68:    // 068 - LIBFPTR_ERROR_SHIFT_EXPIRED - Смена превысила 24 часа
                default:
                    sdErrorCode = SkiDataErrorCode.OtherWarning;
                    fiscalDeviceReady = true;
                    break;
            }
            //this.ErrorOccurred?.Invoke(this, new ErrorOccurredEventArgs(errorDescription, sdErrorCode, fiscalDeviceReady));
            //if (deviceStateReady != fiscalDeviceReady)
            //{
            //    this.DeviceStateChanged?.Invoke(this, new EventArgs());
            //    deviceStateReady = fiscalDeviceReady;
            //}
            return new StateInfo(fiscalDeviceReady, sdErrorCode, errorDescription);
        }
        #endregion
    }
}
