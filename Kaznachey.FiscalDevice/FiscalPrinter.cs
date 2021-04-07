using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Atol.Drivers10.Fptr;
using SkiData.FiscalDevices;
using System.Diagnostics;

namespace Kaznachey.FiscalDevice
{
    class FiscalPrinter : Fptr
    {
        public bool FiscalDeviceReady
        {
            get { return fiscalDeviceReady; }
        }

        private KaznacheyDevice kaznacheyDevice;
        private Fptr fiscalPrinter;
        private bool fiscalDeviceReady;

        public FiscalPrinter(KaznacheyDevice _kaznacheyDevice, string[] IPSettings)
        {
            this.kaznacheyDevice = _kaznacheyDevice;
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"An instance of the FiscalPrinter class is being instantiated (new fiscal device).");
            this.fiscalPrinter = new Fptr();

            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Setting the model of the fiscal printer.");
            // Sets model of the printer to Kaznachey
            // TO DO: Make config file with the ability to select any ATOL printer
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_MODEL, Constants.LIBFPTR_MODEL_KAZNACHEY_FA.ToString());
            // WriteTrace(TraceLevel.Verbose, $"The model of the fiscal printer is set to {fiscalModel}.");

            // Connection via Ethernet
            // TO DO Get type of connection from FiscalDeviceConfiguration
            string connection = Constants.LIBFPTR_PORT_TCPIP.ToString();
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_PORT, connection);
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Installing Fiscal Device via {connection}.");

            // Sets IP address and port of fiscal device
            // If adding serial connection - move to separate method
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS, IPSettings[0]);
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPPORT, IPSettings[1]);
            fiscalPrinter.applySingleSettings();
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Connection Settings: {fiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS)}:" +
                $"{fiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPPORT)}");

            // Test the connection
            fiscalDeviceReady = false;
            if (OpenConnection())
            {
                // Set the Cashier.
                // TODO: Get cashiers name from the settings and set the parameter to fiscal device
                // Enable it only if it's a desktop printer
                // FiscalPrinter.setParam(1021, "Иванов Иван");
                // FiscalPrinter.setParam(1203, "123456789047");
                // Do not print receipts when opening the shift.
                // TO DO: Get that from the settings file.
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_REPORT_ELECTRONICALLY, true);
                SetCurrentTime();
                fiscalDeviceReady = ResultToBool(fiscalPrinter.beep());
            }
            CloseConnection();
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Initialisation succesfull: {fiscalDeviceReady}");

            if (!fiscalDeviceReady)
            {
                kaznacheyDevice.CheckError();
            }
        }

        public bool CloseShift()
        {
            bool shiftClosed = false;
            if (OpenConnection())
            {
                // shiftClosed = fiscalPrinter.getParamInt(Constants.LIBFPTR_PARAM_SHIFT_STATE) == Constants.LIBFPTR_SS_CLOSED;
                // kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Shift is not opened: {shiftClosed}");
                // Set param to print Z-report
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_REPORT_TYPE, Constants.LIBFPTR_RT_CLOSE_SHIFT);
                // Print report
                int attemptCount = 0;
                while (!shiftClosed && attemptCount < 3)
                {
                    attemptCount++;
                    shiftClosed = ResultToBool(fiscalPrinter.report());
                    kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, shift closed: {shiftClosed}");
                    if (!shiftClosed && fiscalPrinter.errorCode() == 69)
                        CancelReceipt();
                }
                if (!shiftClosed || !ResultToBool(fiscalPrinter.checkDocumentClosed()))
                {
                    kaznacheyDevice.WriteTrace(TraceLevel.Error, $"Error while printing Z-report (shift not closed): {fiscalPrinter.errorDescription()}");
                    kaznacheyDevice.CheckError();
                }
            }
            else
            {
                kaznacheyDevice.CheckError();
            }
            CloseConnection();
            return shiftClosed;
        }

        public bool CancelReceipt(Transaction CurrentTransaction)
        {
            bool transactionClosed = false;
            if (OpenConnection())
            {
                transactionClosed = ResultToBool(fiscalPrinter.cancelReceipt());
                if (CurrentTransaction != null)
                    CurrentTransaction.Close();
                CloseConnection();
            }
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"CancelReceipt: {transactionClosed}");
            return transactionClosed;
        }

        public bool CancelReceipt()
        {
            bool transactionClosed = false;
            if (OpenConnection())
            {
                transactionClosed = ResultToBool(fiscalPrinter.cancelReceipt());
                CloseConnection();
            }
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"CancelReceipt: {transactionClosed}");
            return transactionClosed;
        }

        public bool OpenReceipt()
        {
            bool receiptOpen = false;
            int attemptCount = 0;
            while (!receiptOpen && attemptCount < 3)
            {
                attemptCount++;
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Open new receipt on a Fiscal Device. Attempt No {attemptCount}");
                if (OpenConnection())
                {
                    // Print the receipt on the receipt printer (not electronic)
                    fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_RECEIPT_ELECTRONICALLY, false);
                    fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_RECEIPT_TYPE, Constants.LIBFPTR_RT_SELL);
                    if (ResultToBool(fiscalPrinter.openReceipt()))
                    {
                        receiptOpen = true;
                    }
                    else
                    {
                        int errorCode = fiscalPrinter.errorCode();
                        string errorDescription = fiscalPrinter.errorDescription();
                        kaznacheyDevice.WriteTrace(TraceLevel.Error, $"Error opening the receipt: Error {errorCode}: {errorDescription}");
                        if (errorCode == 68)
                        {
                            CloseShift();
                        }
                        else if (errorCode == 69)
                        {
                            CancelReceipt();
                        }
                    }
                }
            }
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"New receipt open: {receiptOpen}");
            return receiptOpen;
        }

        public bool AddPositions(List<Item> items)
        {
            bool positionsAdded = true;
            // Add Items to the receipt
            foreach (var item in items)
            {
                bool positionAdded = false;
                // Name of the position
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_COMMODITY_NAME, item.Name);
                // Set's the price of 1 item
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PRICE, (double)item.UnitPrice);
                // Set quantity
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_QUANTITY, (double)item.Quantity);
                // Set the VAT to 20%
                // TO DO ? Some way to configure VAT
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TAX_TYPE, Constants.LIBFPTR_TAX_VAT20);
                // Set the type of the commodity to SERVICE
                fiscalPrinter.setParam(1212, 4);
                // register the position
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Add new item: {item.ToExtendedString()}");
                int attemptCount = 0;
                while (!positionAdded && attemptCount < 3)
                {
                    attemptCount++;
                    positionAdded = ResultToBool(fiscalPrinter.registration());
                    kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, item added: {positionAdded}");
                }
                if (!positionAdded)
                {
                    kaznacheyDevice.CheckError();
                    positionsAdded = false;
                }
            }
            return positionsAdded;
        }

        public bool AddPayments(List<Payment> payments)
        {
            bool paymentsAdded = true;
            foreach (var payment in payments)
            {
                // Set the payment type to electronic or cash
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Payment type is {payment.PaymentType}");
                bool isElectronicPayment = PaymentType.CreditCard.Equals(payment.PaymentType);
                if (isElectronicPayment)
                {
                    fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PAYMENT_TYPE, Constants.LIBFPTR_PT_ELECTRONICALLY);
                }
                else
                {
                    fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PAYMENT_TYPE, Constants.LIBFPTR_PT_CASH);
                }
                // Amount of payment
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PAYMENT_SUM, (double)payment.Amount);
                bool paymentAdded = false;
                int attemptCount = 0;
                while (!paymentAdded && attemptCount < 3)
                {
                    attemptCount++;
                    paymentAdded = ResultToBool(fiscalPrinter.payment());
                    kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, payment added: {paymentAdded}");
                }
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Add new payment: {payment.ToExtendedString()}");
                if (!paymentAdded)
                {
                    kaznacheyDevice.CheckError();
                    paymentsAdded = false;
                }
                if (isElectronicPayment)
                {
                    PrintElectronicReceipt(payment.Description);
                }
            }
            return paymentsAdded;
        }

        public bool CloseReceipt(Transaction currentTransaction)
        {
            bool transactionClosed = false;
            int attemptCount = 0;
            while (!transactionClosed && attemptCount < 3)
            {
                attemptCount++;
                transactionClosed = ResultToBool(fiscalPrinter.closeReceipt());
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, transaction closed: {transactionClosed}");
            }
            if (transactionClosed && !ResultToBool(fiscalPrinter.checkDocumentClosed()))
            {
                currentTransaction.Close();
            }
            else
            {
                kaznacheyDevice.WriteTrace(TraceLevel.Error, "Unable to close the receipt");
                kaznacheyDevice.CheckError();
            }
            return transactionClosed;
        }

        public void PrintTicketNumber(string ticketID)
        {
            if (ticketID != null)
            {
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT, $"Номер билета: {ticketID}");
                bool ticketNumberPrinted = ResultToBool(fiscalPrinter.printText());
                if (ticketNumberPrinted)
                    kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Ticket ID {ticketID} is printed: {ticketNumberPrinted}");
            }
        }

        private void PrintElectronicReceipt(string electronicReceipt)
        {
            fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT_WRAP, 1);
            foreach (string line in electronicReceipt.Split((char)0x7f))
            {
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT, line);
                fiscalPrinter.printText();
            }
        }

        public bool ResultToBool(int result)
        {
            return result >= 0;
        }


        public void SetCurrentTime()
        {
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Setting date and time: {DateTime.Now}");
            fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_DATE_TIME, DateTime.Now);
        }

        public StateInfo CheckState()
        {
            StateInfo deviceState;
            bool fiscalDeviceReady = false;
            //bool isPaperNearEnd;
            SkiDataErrorCode sdErrorCode = SkiDataErrorCode.Ok;
            string errorDescription = "Todo bien";
            if (OpenConnection())
            {
                fiscalDeviceReady = ResultToBool(fiscalPrinter.beep());
                if (fiscalPrinter.getParamBool(Constants.LIBFPTR_PARAM_PAPER_NEAR_END))
                {
                    // TO DO ЗАКАНЧИВАТЕСЯ БУМАГА
                    //this.IrregularityDetected?.Invoke(this, new IrregularityDetectedEventArgs("Заканчивается бумага", SkiDataIrregularityCode.FiscalDeviceWarning));
                }
                CloseConnection();
            }
            if (fiscalDeviceReady)
            {
                kaznacheyDevice.ClearError(fiscalDeviceReady);
                deviceState = new StateInfo(fiscalDeviceReady, sdErrorCode, errorDescription);
            }
            else
            {
                deviceState = kaznacheyDevice.CheckError();
            }
            return deviceState;
        }

        public bool OpenConnection()
        {
            if (!fiscalPrinter.isOpened())
            {
                fiscalPrinter.open();
            }
            bool isOpened = fiscalPrinter.isOpened();
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Connection to the fiscal device is open: {isOpened}");
            return isOpened;
        }

        public void CloseConnection()
        {
            if (fiscalPrinter.isOpened())
            {
                fiscalPrinter.close();
            }
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Connection to the fiscal device is closed: {!fiscalPrinter.isOpened()}");
        }
    }
}
