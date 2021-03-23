using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Diagnostics;
using SkiData.FiscalDevices;
using Atol.Drivers10.Fptr;
using System.Globalization;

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
            get { return CheckState(); }
        }
        #endregion

        #region Properties
        private bool hasError;
        //private bool hasWarning;
        private IFptr FiscalPrinter;
        private Transaction CurrentTransaction;
        private string _deviceID;
        private string _name;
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
            WriteTrace(TraceLevel.Verbose, $"An instance of the Fptr class is being instantiated (new fiscal device).");
            //The ATOL v10 Library should be @ OEM\FDI folder
            this.FiscalPrinter = new Fptr();

            WriteTrace(TraceLevel.Verbose, $"Setting the model of the fiscal printer.");
            // Sets model of the printer to Kaznachey
            // TO DO: Make config file with the ability to select any ATOL printer
            string fiscalModel = Constants.LIBFPTR_MODEL_KAZNACHEY_FA.ToString();
            FiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_MODEL, fiscalModel);
            WriteTrace(TraceLevel.Verbose, $"The model of the fiscal printer is set to {fiscalModel}.");

            // Connection via Ethernet
            // TO DO Get type of connection from FiscalDeviceConfiguration
            string connection = Constants.LIBFPTR_PORT_TCPIP.ToString();
            FiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_PORT, connection);
            WriteTrace(TraceLevel.Verbose, $"Installing Fiscal Device {fiscalModel} via {connection}.");

            this.DeviceId = configuration.DeviceId;
            this.Name = configuration.DeviceName;
            WriteTrace(TraceLevel.Verbose, $"Device ID: {DeviceId}, Device name: {Name}");

            // Sets IP address and port of fiscal device
            // If adding serial connection - move to separate method
            string[] IPSettings = configuration.CommunicationChannel.Split(':');
            FiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS, IPSettings[0]);
            FiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPPORT, IPSettings[1]);
            FiscalPrinter.applySingleSettings();
            WriteTrace(TraceLevel.Verbose, $"Connection Settings: {FiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS)}:" +
                $"{FiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPPORT)}");

            // Test the connection
            bool result = false;
            if (OpenConnection())
            {
                // Set the Cashier.
                // TODO: Get cashiers name from the settings and set the parameter to fiscal device
                // Enable it only if it's a desktop printer
                // FiscalPrinter.setParam(1021, "Иванов Иван");
                // FiscalPrinter.setParam(1203, "123456789047");
                // Do not print receipts when opening the shift.
                // TO DO: Get that from the settings file.
                FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_REPORT_ELECTRONICALLY, true);
                // Print transaction receipts.
                FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_RECEIPT_ELECTRONICALLY, false);
                SetCurrentTime();
                result = ResultToBool(FiscalPrinter.beep());
            }
            CloseConnection();
            WriteTrace(TraceLevel.Verbose, $"Initialisation succesfull: {result}");

            if (!result)
            {
                CheckForError();
            }
            return new Result(result);
        }

        public Result OpenTransaction(TransactionData transactionData)
        {
            CurrentTransaction = new Transaction(transactionData.ReferenceId);
            WriteTrace(TraceLevel.Verbose, $"Open Transaction ID {CurrentTransaction.TransactionID}");
            int attemptCount = 0;
            while (!CurrentTransaction.IsOpen() && attemptCount < 3)
            {
                attemptCount++;
                WriteTrace(TraceLevel.Verbose, $"Attempt No {attemptCount}");
                if (OpenConnection())
                {
                    // Print the receipt on the receipt printer (not electronic)
                    FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_RECEIPT_TYPE, Constants.LIBFPTR_RT_SELL);
                    if (ResultToBool(FiscalPrinter.openReceipt()))
                    {
                        CurrentTransaction.Open();
                    }
                    else if (FiscalPrinter.errorCode() == 68)
                    {
                        WriteTrace(TraceLevel.Error, $"Error opening the transaction: {FiscalPrinter.errorDescription()}");
                        EndOfDay();
                    }
                    else
                    {
                        CheckForError();
                    }
                }
                else
                {
                    CheckForError();
                }
            }
            if (!CurrentTransaction.IsOpen())
            {
                CloseConnection();
            }
            WriteTrace(TraceLevel.Verbose, $"New transaction is open: {CurrentTransaction.IsOpen()}");
            return new Result(CurrentTransaction.IsOpen());
        }

        public Result AddDiscount(Discount discount)
        {
            // ATM there is no discount handling
            WriteTrace(TraceLevel.Verbose, discount.ToExtendedString());
            return new Result(true);
        }

        public Result AddItem(Item item)
        {
            bool positionAdded = false;
            if (CurrentTransaction.IsOpen())
            {
                //Print number of the ticket
                if (item is ParkingItem parkingItem)
                {
                    FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT, $"Номер билета: {parkingItem.TicketId}");
                    bool ticketNumberPrinted = ResultToBool(FiscalPrinter.printText());
                    WriteTrace(TraceLevel.Verbose, $"Ticket ID {parkingItem.TicketId} is printed: {ticketNumberPrinted}");
                }
                // Name of the position
                FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_COMMODITY_NAME, item.Name);
                // Set's the price of 1 item
                FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PRICE, (double)item.UnitPrice);
                // Set quantity
                FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_QUANTITY, (double)item.Quantity);
                // Set the VAT to 20%
                // TO DO ? Some way to configure VAT
                FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TAX_TYPE, Constants.LIBFPTR_TAX_VAT20);
                // Set the type of the commodity to SERVICE
                FiscalPrinter.setParam(1212, 4);
                // register the position
                WriteTrace(TraceLevel.Verbose, $"Add new item: {item.ToExtendedString()}");
                int attemptCount = 0;
                while (!positionAdded && attemptCount < 3)
                {
                    attemptCount++;
                    positionAdded = ResultToBool(FiscalPrinter.registration());
                    WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, item added: {positionAdded}");
                }
                if (!positionAdded)
                {
                    CheckForError();
                }
            }
            else
            {
                WriteTrace(TraceLevel.Error, $"There is no Open Transaction: {FiscalPrinter.errorDescription()}");
            }
            return new Result(positionAdded);
        }

        public Result AddPayment(Payment payment)
        {
            bool paymentAdded = false;
            if (CurrentTransaction.IsOpen())
            {
                // Set the payment type to electronic or cash
                WriteTrace(TraceLevel.Verbose, $"Payment type is {payment.PaymentType}");
                bool isElectronicPayment = PaymentType.CreditCard.Equals(payment.PaymentType);
                if (isElectronicPayment)
                {
                    FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PAYMENT_TYPE, Constants.LIBFPTR_PT_ELECTRONICALLY);
                }
                else
                {
                    FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PAYMENT_TYPE, Constants.LIBFPTR_PT_CASH);
                }
                // Amount of payment
                FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PAYMENT_SUM, (double)payment.Amount);
                int attemptCount = 0;
                while (!paymentAdded && attemptCount < 3)
                {
                    attemptCount++;
                    paymentAdded = ResultToBool(FiscalPrinter.payment());
                    WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, payment added: {paymentAdded}");
                }
                WriteTrace(TraceLevel.Verbose, $"Add new payment: {payment.ToExtendedString()}");
                if (!paymentAdded)
                {
                    CheckForError();
                }
                if (isElectronicPayment)
                {
                    PrintElectronicReceipt(payment.Description);
                }
            }
            else
            {
                WriteTrace(TraceLevel.Error, $"There is no Open Transaction: {FiscalPrinter.errorDescription()}");
            }
            return new Result(paymentAdded);
        }

        private void PrintElectronicReceipt(string electronicReceipt)
        {
            FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT_WRAP, 1);
            foreach (string line in electronicReceipt.Split((char)0x7f))
            {
                FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT, line);
                FiscalPrinter.printText();
            }
        }

        public TransactionResult CloseTransaction()
        {
            bool transactionClosed = false;
            if (CurrentTransaction.IsOpen())
            {
                int attemptCount = 0;
                while (!transactionClosed && attemptCount < 3)
                {
                    attemptCount++;
                    transactionClosed = ResultToBool(FiscalPrinter.closeReceipt());
                    WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, transaction closed: {transactionClosed}");
                }
                if (transactionClosed && !ResultToBool(FiscalPrinter.checkDocumentClosed()))
                {
                    CurrentTransaction.Close();
                }
                else
                {
                    CheckForError();
                }
            }
            else
            {
                WriteTrace(TraceLevel.Error, "There is no open transaction to close.");
            }
            return new TransactionResult(transactionClosed, CurrentTransaction.TransactionID, "", new ReceiptElement[0]);
        }

        public void Dispose()
        {
            WriteTrace(TraceLevel.Verbose, "Disposal of the fiscal driver");
            this.FiscalPrinter.destroy();
        }

        public Result EndOfDay()
        {
            bool shiftClosed = false;
            if (OpenConnection())
            {
                // Set param to print Z-report
                FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_REPORT_TYPE, Constants.LIBFPTR_RT_CLOSE_SHIFT);
                // Print report
                int attemptCount = 0;
                while (!shiftClosed && attemptCount < 3)
                {
                    attemptCount++;
                    shiftClosed = ResultToBool(FiscalPrinter.report());
                    WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, shift closed: {shiftClosed}");
                }
                if (!shiftClosed || !ResultToBool(FiscalPrinter.checkDocumentClosed()))
                {
                    WriteTrace(TraceLevel.Error, $"Error while printing Z-report (shift not closed): {FiscalPrinter.errorDescription()}");
                    CheckForError();
                }
            }
            else
            {
                CheckForError();
            }
            CloseConnection();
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
            this.WriteTrace(TraceLevel.Verbose, $"SetDisplayLanguage - {cultureInfo.EnglishName}");
            // Set LangIndex = 1???
        }

        public void StartServiceDialog(IntPtr windowHandle, ServiceLevel serviceLevel)
        {
            throw new NotImplementedException();
        }

        public Result VoidTransaction()
        {
            if (OpenConnection() && CurrentTransaction.IsOpen())
            {
                if (ResultToBool(FiscalPrinter.cancelReceipt()))
                {
                    CurrentTransaction.Close();
                }
                else
                {
                    CheckForError();
                }
            }
            return new Result(!CurrentTransaction.IsOpen());
        }

        Result IFiscalDevice.CloseTransaction()
        {
            WriteTrace(TraceLevel.Error, "Used IFiscalDevice.CloseTransaction()!!!");
            return new Result(CloseTransaction().MethodSuccessful);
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
            FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_DATE_TIME, DateTime.Now);
        }

        private StateInfo CheckState()
        {
            bool fiscalDeviceReady = false;
            //bool isPaperNearEnd;
            SkiDataErrorCode sdErrorCode = SkiDataErrorCode.Ok;
            string errorDescription = "Todo bien";
            if (OpenConnection())
            {
                fiscalDeviceReady = ResultToBool(FiscalPrinter.beep());
                //isPaperNearEnd = Kaznachey.getParamBool(Constants.LIBFPTR_PARAM_PAPER_NEAR_END);
                //if (isPaperNearEnd)
                //{
                //    hasWarning = true;
                //    this.IrregularityDetected?.Invoke(this, new IrregularityDetectedEventArgs("Заканчивается бумага", SkiDataIrregularityCode.FiscalDeviceWarning));
                //}
                CloseConnection();
            }
            if (fiscalDeviceReady)
            {
                if (hasError) // || hasWarning)
                {
                    ClearError(fiscalDeviceReady);
                }
            }
            else
            {
                sdErrorCode = SkiDataErrorCode.CommunicationError;
                errorDescription = "Something is wrong";
            }
            return new StateInfo(fiscalDeviceReady, sdErrorCode, errorDescription);
        }

        private void ClearError(bool fiscalDeviceReady)
        {
            this.ErrorCleared?.Invoke(this, new ErrorClearedEventArgs(SkiDataErrorCode.Ok, fiscalDeviceReady));
            hasError = false;
        }

        private StateInfo CheckForError()
        {
            int errorCode = FiscalPrinter.errorCode();
            string errorDescription = FiscalPrinter.errorDescription();
            WriteTrace(TraceLevel.Error, $"Fiscal device error: {errorCode}: {errorDescription}");
            SkiDataErrorCode sdErrorCode = SkiDataErrorCode.Ok;
            bool fiscalDeviceReady = true;
            switch (errorCode)
            {
                // Errors communicating with the device
                case 1:   // 001 - LIBFPTR_ERROR_CONNECTION_DISABLED - Соединение не установлено
                case 2:   // 002 - LIBFPTR_ERROR_NO_CONNECTION - Нет связи
                case 3:   // 003 - LIBFPTR_ERROR_PORT_BUSY - Порт занят
                case 4:   // 004 - LIBFPTR_ERROR_PORT_NOT_AVAILABLE - Порт недоступен
                    sdErrorCode = SkiDataErrorCode.CommunicationError;
                    fiscalDeviceReady = false;
                    break;
                // Internal errors that prevents device from working
                case 5:   // 005 - LIBFPTR_ERROR_INCORRECT_DATA - Некорректные данные от устройства
                case 6:   // 006 - LIBFPTR_ERROR_INTERNAL - Внутренняя ошибка библиотеки
                case 8:   // 008 - LIBFPTR_ERROR_NO_REQUIRED_PARAM - Не найден обязательный параметр
                case 9:   // 009 - LIBFPTR_ERROR_INVALID_SETTINGS - Некорректные настройки
                case 10:  // 010 - LIBFPTR_ERROR_NOT_CONFIGURED - Драйвер не настроен
                case 14:  // 014 - LIBFPTR_ERROR_NOT_LOADED - Не удалось загрузить библиотеку -- ОСТАНОВИЛСЯ ТУТ
                    sdErrorCode = SkiDataErrorCode.ConfigurationError;
                    fiscalDeviceReady = false;
                    break;
                // Some other errors that I don't yet know how to handle
                case 7:   // 007 - LIBFPTR_ERROR_UNSUPPORTED_CAST - Неподдерживаемое преобразование типа параметра
                case 11:  // 011 - LIBFPTR_ERROR_NOT_SUPPORTED - Не поддерживается в данной версии (драйвера или ККТ)
                case 12:  // 012 - LIBFPTR_ERROR_INVALID_MODE - Не поддерживается в данном режиме
                case 13:  // 013 - LIBFPTR_ERROR_INVALID_PARAM - Нeкорректное значение параметра
                    sdErrorCode = SkiDataErrorCode.OtherWarning;
                    fiscalDeviceReady = true;
                    break;
                // Internal errors that require action and do not prevent device from working
                case 68:
                    sdErrorCode = SkiDataErrorCode.CommunicationError;
                    fiscalDeviceReady = true;
                    break;
            }
            this.ErrorOccurred?.Invoke(this, new ErrorOccurredEventArgs(errorDescription, sdErrorCode, fiscalDeviceReady));
            return new StateInfo(fiscalDeviceReady, sdErrorCode, errorDescription);
        }

        private bool ResultToBool(int result)
        {
            return result >= 0;
        }

        private bool OpenConnection()
        {
            if (!FiscalPrinter.isOpened())
            {
                FiscalPrinter.open();
            }
            bool isOpened = FiscalPrinter.isOpened();
            WriteTrace(TraceLevel.Verbose, $"Connection to the fiscal device is open: {isOpened}");
            return isOpened;
        }

        private void CloseConnection()
        {
            if (FiscalPrinter.isOpened())
            {
                FiscalPrinter.close();
            }
            WriteTrace(TraceLevel.Verbose, $"Connection to the fiscal device is closed: {!FiscalPrinter.isOpened()}");
        }
        #endregion
    }
}
