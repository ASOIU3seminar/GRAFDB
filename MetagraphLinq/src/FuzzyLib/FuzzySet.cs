using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace FuzzyLib
{
    /// <summary>
    /// Элемент нечеткого множества
    /// </summary>
    public interface FSItem<T> 
    {
        /// <summary>
        /// Строковое представление элемента нечеткого множества
        /// </summary>
        public abstract string ToStr(); 

        /// <summary>
        /// Клонирование элемента нечеткого множества
        /// </summary>
        public T Clone();
    }

    /// <summary>
    /// Элемент со степенью принадлежности
    /// </summary>
    public class FSSingleton<T> 
        where T: FSItem<T>
    {
        /// <summary>
        /// Значение элемента нечеткого множества
        /// </summary>
        public T Value { get; set; }
        
        /// <summary>
        /// Степень принадлежности элемента множеству
        /// </summary>
        public double Grade { get; set; }

        public FSSingleton(T value, double degree)
        {
            this.Value = value;
            this.Grade = degree;
        }

        /// <summary>
        /// Клонирование элемента со степенью принадлежности
        /// </summary>
        /// <returns></returns>
        public FSSingleton<T> Clone()
        {
            return new FSSingleton<T>(this.Value.Clone(), this.Grade);
        }
    }

    /// <summary>
    /// Нормальное или субнормальное нечеткое множество
    /// </summary>
    public enum FSNormalizationType
    {
        Normal, SubNormal
    }


    /// <summary>
    /// Нечеткое множество
    /// </summary>
    public class FS<T>
        where T : FSItem<T>
    {
        const double ConstCrossoverGrade = 0.5;

        private List<FSSingleton<T>> dataList = new List<FSSingleton<T>>();

        public FS() { }

        /// <summary>
        /// Копирующий конструктор
        /// </summary>
        public FS(List<FSSingleton<T>> newData)
        {
            this.dataList = newData;
        }
        
        /// <summary>
        /// Добавление одного элемента
        /// </summary>
        public void Add(T value, double degree) 
            => this.dataList.Add(new FSSingleton<T>(value, degree));

        /// <summary>
        /// Добавление списка элементов
        /// </summary>
        public void Add(IEnumerable<FSSingleton<T>> items)
        {
            foreach (var item in items)
            {
                this.Add(item.Value, item.Grade);
            }
        }

        /// <summary>
        /// Строковое представление нечеткого множества
        /// </summary>
        public override string ToString()
        {
            var tmp = (from i in this.dataList select i.Grade.ToString() + "/" + i.Value.ToStr()).ToList();
            return String.Join("+", tmp);
        }

        /// <summary>
        /// Проверка что множество нормально или субнормально
        /// </summary>
        public FSNormalizationType getNormalizationType()
        {
            int cnt = this.dataList.Count(x => x.Grade == 1.0);
            if (cnt > 0) return FSNormalizationType.Normal;
            else return FSNormalizationType.SubNormal;
        }

        /// <summary>
        /// Проверка что множество нормально или субнормально - вывод в виде строки
        /// </summary>
        public string getNormalizationTypeStr()  
        {
            FSNormalizationType result = this.getNormalizationType();
            return result switch
            {
                FSNormalizationType.Normal => "Множество нормально",
                FSNormalizationType.SubNormal => "Множество субнормально",
                _ => ""
            };
        }

        /// <summary>
        /// Нормализация нечеткого множества
        /// </summary>
        /// <returns></returns>
        public FS<T> Normalize()
        {
            if (this.getNormalizationType() == FSNormalizationType.Normal) 
                return new FS<T>((from i in this.dataList select i.Clone()).ToList());
            else
            {
                double maxGrade = this.dataList.Max(x => x.Grade);
                var lstData = from i in this.dataList select new FSSingleton<T>(i.Value.Clone(), i.Grade/maxGrade);
                return new FS<T>(lstData.ToList());
            }
        }

        /// <summary>
        /// Получение нового нечеткого множества из текущего на основе условия
        /// </summary>
        private FS<T> getNewFSWithCondition(Func<FSSingleton<T>, bool> condition)
        {
            var tmp = this.dataList
                .Where(condition)
                .Select(x => x.Clone())
                .ToList();
            return new FS<T>(tmp);
        }

        /// <summary>
        /// Свойство возвращает четкое множество по нечеткому
        /// </summary>
        public List<T> Crisp 
        {
            get
            {
                return (from i in this.dataList select i.Value.Clone()).ToList();
            }
        }

        /// <summary>
        /// Строковое представление четкого множества
        /// </summary>
        public string CrispString
        {
            get
            {
                var tmpCrisp = this.Crisp;
                var tmp = (from i in tmpCrisp select i.ToStr()).ToList();
                return String.Join("+", tmp);
            }
        }

        /// <summary>
        /// Получение точек перехода
        /// </summary>
        public FS<T> getCrossoverPoints()
        {
            return this.getNewFSWithCondition(x => x.Grade == ConstCrossoverGrade);
        }


        /// <summary>
        /// Support - четкое множество элементов с функцией принадлежности (ФП) большей нулю
        /// </summary>
        public FS<T> getSupport()
        {
            return this.getNewFSWithCondition(x => x.Grade > 0);
        }

        /// <summary>
        /// Kernel - четкое множество элементов с ФП == 1
        /// </summary>
        public FS<T> getKernel()
        {
            return this.getNewFSWithCondition(x => x.Grade == 1);
        }

        /// <summary>
        /// Альфа-отсечение - четкое множество элементов с ФП >= альфа
        /// </summary>
        public FS<T> getAlphaCut(double alpha)
        {
            return this.getNewFSWithCondition(x => x.Grade >= alpha);
        }

        /// <summary>
        /// Строгое альфа-отсечение - четкое множество элементов с ФП > альфа
        /// </summary>
        public FS<T> getAlphaCutStrong(double alpha)
        {
            return this.getNewFSWithCondition(x => x.Grade > alpha);
        }

    }
}