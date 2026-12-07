using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FuzzyLib
{
    public class ExampleIntFuzzy : FSItem<ExampleIntFuzzy>
    {
        public int Number { get; set; }

        public ExampleIntFuzzy(int num) => this.Number = num;

        public override string ToString()
        {
            return this.Number.ToString();
        }

        public string ToStr()
        {
            return this.ToString();
        }

        public ExampleIntFuzzy Clone()
        {
            return new ExampleIntFuzzy(this.Number);
        }
    }
}
